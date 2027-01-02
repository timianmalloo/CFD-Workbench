using System.Globalization;
using System.Text;
using CfdWorkbench.Analysis.CfdRun;
using CfdWorkbench.Analysis.Results;
using CfdWorkbench.Core;
using CfdWorkbench.Core.CfdRun;
using CfdWorkbench.Tests.Shared;
using static CfdWorkbench.Analysis.Tests.AnalysisChecks;

namespace CfdWorkbench.Analysis.Tests;

/// <summary>
/// Red-first Analysis harvester tests (docs/design/cfd-run-pipeline.md §7.1, §9):
/// OpenFOAM forceCoeffs/solverInfo/yPlus/wallShearStress/wingSurface &amp; SU2 history.csv parsing,
/// fail-closed CFD-HARVEST-COLUMNS on unknown/missing headers, DR-F2-1 turbulence bounding detection,
/// and wallShearStress absence handling.
/// </summary>
internal static class CfdHarvesterTests
{
    internal static void Run()
    {
        Check("Harvester_OpenFoamAndSu2_FailClosedOnUnknownColumns", Harvester_OpenFoamAndSu2_FailClosed);
        Check("Harvester_Su2WingPitch", Su2WingPitch);
        Check("Harvester_Su2ByteLimit", Su2ByteLimit);
        Check("Harvester_Su2GrowingHistory", Su2GrowingHistory);
        Check("Harvester_Su2Nonfinite", Su2Nonfinite);
        Check("Harvester_Su2ForceHistoriesNotJudged", Su2ForceHistories);
        Check("Harvester_Su2Reopen", Su2Reopen);
        Check("Harvester_Su2SectionNeverInBand", Su2SectionNeverInBand);
        Check("Harvester_Su2OutsideOpenFoamCurve", Su2OutsideOpenFoamCurve);
        Check("Harvester_Su2RestartFromConfig", Su2RestartFromConfig);
        Check("Harvester_Su2RefusesSst", () => WithSu2Case((dir, model) =>
        {
            WriteValidSu2Outputs(dir);
            AssertContractErrorContains("CFD-BACKEND-UNSUPPORTED", "SST",
                () => Harvest(dir, model with { TurbulenceModel = TurbulenceModelKind.KOmegaSst }));
        }));
        Check("Harvester_DrF21_BoundingAndWallShearStressAbsence", Harvester_BoundingAndWssAbsence);
        Check("Harvester_NoLogOrNoEndLine_CriterionNotMet", Harvester_NoLogOrNoEndLine);
        Check("Harvester_NewestTimeOlderThanTheLastForceRow_Refused", Harvester_StaleTimeDirectory);
        Check("Harvester_FinalFieldsNotWhole_OrATableOfAnotherTime_Refused", Harvester_FinalFieldsAndTimes);
        Check("Harvester_IterationLimit_NeverConverged", Harvester_IterationLimit_NeverConverged);
        Check("Harvester_Fr074History_StillDriftingAtTheOldStop_SettledAtTheNew", Harvester_DriftOnARealHistory);
        Check("Harvester_V2512SurfaceFiles_PressureAndWallShearStress", Harvester_V2512SurfaceFiles);
        Check("Harvester_YPlusP95_AreaWeightedFromTheWallFaces_MaxWithoutThem", Harvester_YPlusP95AreaWeighted);
    }

    // CFD lens F4 (run f2ced503 review): v2512 writes one raw file per field (p_wing.raw, wallShearStress_wing.raw with
    // vector columns). The surface evidence read only the first file, so it said "no wall shear stress".
    private static void Harvester_V2512SurfaceFiles()
    {
        string ofDir = Path.Combine(Path.GetTempPath(), "cfdw-harv-raw-" + Guid.NewGuid().ToString("N"));
        try
        {
            using var session = CfdRunPipelineTests.OpenDefault();
            var model = CfdRunPipelineTests.BuildSampleModel(session, CfdBackendKind.OpenFoamEsi);
            CfdRunFakes.WriteValidOpenFoamOutputs(ofDir, "500");
            string surfDir = Path.Combine(ofDir, "postProcessing", "wingSurface", "500");
            File.Delete(Path.Combine(surfDir, "wing.raw"));
            // The headers as v2512 writes them (run f2ced503, wingSurface/1614).
            File.WriteAllText(Path.Combine(surfDir, "p_wing.raw"),
                "# p  POINT_DATA 2\n# x y z  p\n0.0061 0 0.0038 -19.6\n0.05 0 0.002 12.0\n", Encoding.UTF8);
            File.WriteAllText(Path.Combine(surfDir, "wallShearStress_wing.raw"),
                "# wallShearStress  POINT_DATA 2\n# x y z  wallShearStress_x wallShearStress_y wallShearStress_z\n" +
                "0.0061 0 0.0038 -0.206 -1.8e-18 -0.058\n0.05 0 0.002 -0.031 0 0.004\n", Encoding.UTF8);

            var res = CfdOutputHarvester.HarvestOpenFoam(ofDir, Guid.NewGuid().ToString("D"), model.ComputeMeshHash(), model, "End\n");

            var surface = res.FieldEvidence.Where(e => e.Kind == "surface").ToArray();
            Equal(true, surface.Any(e => e.Fields.Contains("p")), "the pressure file is read");
            Equal(true, surface.Any(e => e.Fields.Contains("wallShearStress_x") && e.HasWallShearStress), "the wall shear stress file is read");
            Equal("", string.Join(", ", surface.Select(e => e.SeparationCriterion).Where(c => c is not null)), "a separation criterion that no code computes");
        }
        finally
        {
            if (Directory.Exists(ofDir)) Directory.Delete(ofDir, recursive: true);
        }
    }

    /// <summary>
    /// G-03 and the completion oracle: with no log, and with one that holds every iteration but not the solver's End line, the bounding
    /// count is not recorded and the criterion is not met. A log on disk goes on after End with what the runner and GNU time print.
    /// </summary>
    private static void Harvester_NoLogOrNoEndLine()
    {
        string dir = Path.Combine(Path.GetTempPath(), "cfdw-harv-end-" + Guid.NewGuid().ToString("N"));
        try
        {
            using var session = CfdRunPipelineTests.OpenDefault();
            var model = CfdRunPipelineTests.BuildSampleModel(session, CfdBackendKind.OpenFoamEsi);
            CfdRunFakes.WriteValidOpenFoamOutputs(dir, "500");
            HarvestResult Harvest(string? log) => CfdOutputHarvester.HarvestOpenFoam(dir, Guid.NewGuid().ToString("D"), model.ComputeMeshHash(), model, log);
            string iterations = FakeCfdRunSubstrate.SolverLog(500);
            foreach (string? log in new[] { null, iterations, iterations + "End of the warning\n", "End\n" + iterations })
            {
                var res = Harvest(log);
                string what = log is null ? "no log" : "a log that ends in: " + log[^20..].Trim();
                Equal<int?>(null, res.ResidualSummary.TurbulenceBoundingCountInWindow, what + ": the bounding count is not recorded");
                Equal(false, res.ResidualSummary.CriterionMet, what + ": the criterion is not met");
                Equal("the solver log was not read to its end", CfdRunStateMachine.CriterionShortfall(res.ResidualSummary, res.SolverLogReadTo));
            }
            foreach (string tail in new[] { "End\n", "End\r\n", "End\n\nFinalising parallel run\n\tExit status: 0\n" })
                Equal(true, Harvest(iterations + tail).ResidualSummary is { CriterionMet: true, TurbulenceBoundingCountInWindow: 0 }, "a log that the solver ended: " + tail.Trim());
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }

    /// <summary>T-03c: a solver that was cut off between two writes leaves force rows past its last fields; the two are not one result.</summary>
    private static void Harvester_StaleTimeDirectory()
    {
        string dir = Path.Combine(Path.GetTempPath(), "cfdw-harv-stale-" + Guid.NewGuid().ToString("N"));
        try
        {
            using var session = CfdRunPipelineTests.OpenDefault();
            var model = CfdRunPipelineTests.BuildSampleModel(session, CfdBackendKind.OpenFoamEsi);
            CfdRunFakes.WriteValidOpenFoamOutputs(dir, "500");
            string log = FakeCfdRunSubstrate.SolverLog(500) + "End\n";
            Directory.Move(Path.Combine(dir, "500"), Path.Combine(dir, "450"));
            AssertContractErrorContains("CFD-HARVEST-STALE-TIME", "450", () =>
                CfdOutputHarvester.HarvestOpenFoam(dir, Guid.NewGuid().ToString("D"), model.ComputeMeshHash(), model, log));
            Directory.Move(Path.Combine(dir, "450"), Path.Combine(dir, "500"));
            Equal(true, CfdOutputHarvester.HarvestOpenFoam(dir, Guid.NewGuid().ToString("D"), model.ComputeMeshHash(), model, log).ResidualSummary.CriterionMet,
                "the same files with the last iteration written");
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }

    /// <summary>
    /// The completion oracle over the files: a log that says End and whole tables do not make a result of a final time whose fields are gone or cut
    /// short, and every table ends at that time (47 whole stored v2512 cases do, read 2026-12-30).
    /// </summary>
    private static void Harvester_FinalFieldsAndTimes()
    {
        string dir = Path.Combine(Path.GetTempPath(), "cfdw-harv-final-" + Guid.NewGuid().ToString("N")), root = dir + "-run";
        try
        {
            using var session = CfdRunPipelineTests.OpenDefault();
            var model = CfdRunPipelineTests.BuildSampleModel(session, CfdBackendKind.OpenFoamEsi);
            string log = FakeCfdRunSubstrate.SolverLog(500) + "End\n";
            string Answer(Action<string> damage)
            {
                if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
                CfdRunFakes.WriteValidOpenFoamOutputs(dir, "500");
                damage(dir);
                try { return "criterion met: " + CfdOutputHarvester.HarvestOpenFoam(dir, Guid.NewGuid().ToString("D"), model.ComputeMeshHash(), model, log).ResidualSummary.CriterionMet; }
                catch (ContractError e) { return e.Code + " " + e.Reason; }
                catch (IndexOutOfRangeException e) { return "not refused by name: " + e.Message; }
            }
            static void Empty(string d) { foreach (string file in Directory.GetFiles(Path.Combine(d, "500"))) File.Delete(file); }
            static Action<string> EndsAt(string time, string table) => d =>
            {
                string path = Path.Combine(d, "postProcessing", table);
                File.WriteAllText(path, File.ReadAllText(path).Replace("\n500\t", "\n" + time + "\t", StringComparison.Ordinal));
            };
            var wrong = new List<string>();
            void Refused(string what, string code, string names, Action<string> damage)
            {
                string answer = Answer(damage);
                if (!answer.StartsWith(code + " ", StringComparison.Ordinal) || !answer.Contains(names, StringComparison.Ordinal)) wrong.Add($"{what}: {answer}");
            }
            Equal("criterion met: True", Answer(_ => { }), "the whole files");
            Refused("an empty final time", "CFD-NO-OUTPUTS", "500", Empty);
            Refused("no pressure", "CFD-NO-OUTPUTS", "500/p", d => File.Delete(Path.Combine(d, "500", "p")));
            Refused("no turbulence field of the model", "CFD-NO-OUTPUTS", "500/nuTilda", d => File.Move(Path.Combine(d, "500", "nuTilda"), Path.Combine(d, "500", "k")));
            Refused("a velocity cut short", "CFD-NO-OUTPUTS", "500/U", d => File.WriteAllText(Path.Combine(d, "500", "U"), File.ReadAllText(Path.Combine(d, "500", "U"))[..^40]));
            Refused("a written time after the last force", CfdOutputHarvester.StaleTimeCode, "550", d => CfdRunFakes.WriteValidOpenFoamCheckpoint(d, "550"));
            Refused("residuals of another time", CfdOutputHarvester.StaleTimeCode, "400", EndsAt("400", "solverInfo/0/solverInfo.dat"));
            Refused("y+ of another time", CfdOutputHarvester.StaleTimeCode, "400", EndsAt("400", "yPlus/0/yPlus.dat"));
            Refused("wall shear stress of another time", CfdOutputHarvester.StaleTimeCode, "400", EndsAt("400", "wallShearStress/0/wallShearStress.dat"));
            Refused("a surface sample of another time", CfdOutputHarvester.StaleTimeCode, "450",
                d => Directory.Move(Path.Combine(d, "postProcessing", "wingSurface", "500"), Path.Combine(d, "postProcessing", "wingSurface", "450")));

            // A row is whole when it has a finite number, or a vector of three, in each column that is not a name: the last row and any other.
            static Action<string> Row(string table, string from, string to) => d =>
            {
                string path = Path.Combine(d, "postProcessing", table), text = File.ReadAllText(path);
                if (!text.Contains(from, StringComparison.Ordinal)) throw new InvalidOperationException(table + " does not hold " + from);
                File.WriteAllText(path, text.Replace(from, to, StringComparison.Ordinal));
            };
            const string wss = "wallShearStress/0/wallShearStress.dat", yPlus = "yPlus/0/yPlus.dat", info = "solverInfo/0/solverInfo.dat", surface = "wingSurface/500/wing.raw", forces = "forceCoeffs/0/coefficient.dat";
            foreach (var (what, table, from, to) in new[]
            {
                ("a time alone", wss, "500\twing\t(-5 0 0)\t(20 0 0)", "500"), ("one vector", wss, "\t(20 0 0)", ""), ("a vector cut short", wss, "(20 0 0)", "(20 0"), ("a vector of two", wss, "(20 0 0)", "(20 0)"),
                ("a vector that is not finite", wss, "(20 0 0)", "(20 nan 0)"), ("a number for a vector", wss, "(20 0 0)", "20"),
                ("no average", yPlus, "\t0.45", ""), ("a minimum that is not finite", yPlus, "0.12", "nan"),
                ("a final residual that is not a number", info, "2.0e-4\t1.0e-4\t2\t", "2.0e-4\tnan\t2\t"), ("a last row cut short", info, "\t2.0e-5\t2\ttrue", ""),
                ("a sample row cut short", surface, " 1.00 8.5", ""), ("a sample that is not finite", surface, "650.0", "inf")
            })
                Refused($"{table}: {what}", "CFD-HARVEST-COLUMNS", Path.GetFileName(table), Row(table, from, to));
            Refused("a force row in the middle that is cut short", "CFD-HARVEST-COLUMNS", "coefficient.dat", d =>
            {
                string path = Path.Combine(d, "postProcessing", forces);
                string[] rows = File.ReadAllLines(path);
                rows[400] = rows[400].Split('\t')[0];
                File.WriteAllLines(path, rows);
            });

            // The product's own path: code 0, End in the log, whole tables, and nothing in the final time.
            var run = new CfdCasePipelineService(session, new FakeCfdRunSubstrate(root, cancelDuringSolve: false, writeValidOutputsOnSolve: true) { OnSolveOutputs = Empty })
                .ExecuteAsync(model, BackendCapability.OpenFoamEsiV2512).GetAwaiter().GetResult().Run;
            if (run.CurrentState != CfdRunState.Failed || run.Events[^1].Code != "CFD-NO-OUTPUTS") wrong.Add($"the pipeline recorded {run.CurrentState} {run.Events[^1].Code}");
            Equal("", string.Join(" | ", wrong), "what was taken for a result");
        }
        finally
        {
            foreach (string made in new[] { dir, root })
                if (Directory.Exists(made)) Directory.Delete(made, recursive: true);
        }
    }

    // CFD lens F2 (run f2ced503 review): a solve that stops at its iteration limit ran out of iterations; it did not
    // converge, so it never gets the Converged label, even when the DR-F2-1 window looks clean.
    private static void Harvester_IterationLimit_NeverConverged()
    {
        string ofDir = Path.Combine(Path.GetTempPath(), "cfdw-harv-limit-" + Guid.NewGuid().ToString("N"));
        try
        {
            using var session = CfdRunPipelineTests.OpenDefault();
            // The stub's last time is 500 (its force rows end there) and the model's limit is 500: the log ends at the limit.
            var model = CfdRunPipelineTests.BuildSampleModel(session, CfdBackendKind.OpenFoamEsi) with { MaxIterations = 500 };
            CfdRunFakes.WriteValidOpenFoamOutputs(ofDir, "500");
            var res = CfdOutputHarvester.HarvestOpenFoam(ofDir, Guid.NewGuid().ToString("D"), model.ComputeMeshHash(), model,
                solverLog: FakeCfdRunSubstrate.SolverLog(500) + "End\n");

            Equal(true, res.ResidualSummary.RanToIterationLimit);
            Equal(false, res.ResidualSummary.CriterionMet);
            // A passed mesh gate, so the null below is the iteration limit's, not the gate's.
            var passedGate = new MeshGateResult(true, "wall-resolved", 53.5, 1.57, 1.57, 6.8e-12, 1.1e-4, 2.2e-5, 1.0, 1.0, [], 0.92, 0.92, false, []);
            Equal<string?>(null, CfdRunStateMachine.FormatConvergedLabel(res.ResidualSummary, outputsComplete: true, passedGate));
            // A record sealed before this rule (criterion met at the limit) still gets no Converged label.
            Equal<string?>(null, CfdRunStateMachine.FormatConvergedLabel(res.ResidualSummary with { CriterionMet = true }, outputsComplete: true, passedGate));
        }
        finally
        {
            if (Directory.Exists(ofDir)) Directory.Delete(ofDir, recursive: true);
        }
    }

    /// <summary>
    /// FR-075 on the run that showed it. The FR-074 medium mesh stopped at iteration 936 under caps 1e-4 and 2e-5, labelled
    /// Converged; solved on to 2334, its Cl moved 1.5e-4 and its Cd 2.0e-5. The new stop rule ends it at 2006.
    /// </summary>
    private static void Harvester_DriftOnARealHistory()
    {
        string dir = Path.Combine(Path.GetTempPath(), "cfdw-harv-drift-" + Guid.NewGuid().ToString("N"));
        try
        {
            using var session = CfdRunPipelineTests.OpenDefault();
            var model = CfdRunPipelineTests.BuildSampleModel(session, CfdBackendKind.OpenFoamEsi) with { MaxIterations = 4000, ClHalfBandCap = 1e-4, CdHalfBandCap = 2e-5 };
            CfdRunFakes.WriteValidOpenFoamOutputs(dir, "500");
            string[] history = File.ReadAllLines(Path.Combine(StripFixtureTests.RepoRoot(), "tests", "CfdWorkbench.Analysis.Tests",
                "Fixtures", "cfd", "forceCoeffs-fr074-medium-v2512.dat"));
            ResidualSummary StoppedAt(int iteration)
            {
                CfdRunFakes.WriteValidOpenFoamOutputs(dir, iteration.ToString(CultureInfo.InvariantCulture));
                File.WriteAllLines(Path.Combine(dir, "postProcessing", "forceCoeffs", "0", "coefficient.dat"), history.Take(2 + iteration));
                return CfdOutputHarvester.HarvestOpenFoam(dir, Guid.NewGuid().ToString("D"), model.ComputeMeshHash(), model,
                    FakeCfdRunSubstrate.SolverLog(iteration) + "End\n").ResidualSummary;
            }

            var old = StoppedAt(936);
            Equal(true, old.ClHalfBandUi <= 1e-4 && old.CdHalfBandUi <= 2e-5, "inside both half-band caps");
            Equal(true, old.ClDriftToCome >= 1.5e-4, $"the estimate covers what Cl went on to move: {old.ClDriftToCome}");
            Equal(true, old.CdDriftToCome >= 2.0e-5, $"and Cd: {old.CdDriftToCome}");
            Equal(false, old.CriterionMet);

            var settled = StoppedAt(2006);
            Equal(true, settled.CriterionMet, $"settled: Cl {settled.ClDriftToCome}, Cd {settled.CdDriftToCome}");
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }

    private static void Harvester_OpenFoamAndSu2_FailClosed()
    {
        string ofDir = Path.Combine(Path.GetTempPath(), "cfdw-harv-of-" + Guid.NewGuid().ToString("N"));
        string su2Dir = Path.Combine(Path.GetTempPath(), "cfdw-harv-su2-" + Guid.NewGuid().ToString("N"));
        try
        {
            using var session = CfdRunPipelineTests.OpenDefault();
            var ofModel = CfdRunPipelineTests.BuildSampleModel(session, CfdBackendKind.OpenFoamEsi);
            string runId = Guid.NewGuid().ToString("D");
            string meshHash = ofModel.ComputeMeshHash();

            // 1. Valid OpenFOAM outputs harvest cleanly.
            CfdRunFakes.WriteValidOpenFoamOutputs(ofDir, "500");
            var ofResult = CfdOutputHarvester.HarvestOpenFoam(ofDir, runId, meshHash, ofModel, solverLog: FakeCfdRunSubstrate.SolverLog(500) + "End\n");
            Equal(true, ofResult.ResidualSummary.CriterionMet);
            Equal(true, ofResult.HasWallShearStress);
            Equal(true, ofResult.YPlusP95 is <= 1.0);
            Equal(true, ofResult.YPlusMax is <= 2.0);
            Equal("500", ofResult.FinalTimeDirectory);
            Equal(true, ofResult.FieldEvidence.Count >= 1);
            Equal(true, ofResult.FieldEvidence[0].HasWallShearStress);
            Equal(null, ofResult.FieldEvidence[0].SeparationCriterion, "a separation criterion that no code computes");

            // 2. Mutated column header in forceCoeffs -> fails closed with CFD-HARVEST-COLUMNS naming file!
            string coeffPath = Path.Combine(ofDir, "postProcessing", "forceCoeffs", "0", "coefficient.dat");
            string originalCoeff = File.ReadAllText(coeffPath, Encoding.UTF8);
            File.WriteAllText(coeffPath, originalCoeff.Replace("Cl", "LiftCoeffUnknown", StringComparison.Ordinal), Encoding.UTF8);
            AssertContractErrorContains("CFD-HARVEST-COLUMNS", "coefficient.dat", () =>
                CfdOutputHarvester.HarvestOpenFoam(ofDir, runId, meshHash, ofModel));
            File.WriteAllText(coeffPath, originalCoeff, Encoding.UTF8);

            // 3. Mutated column header in solverInfo -> fails closed with CFD-HARVEST-COLUMNS!
            string solverInfoPath = Path.Combine(ofDir, "postProcessing", "solverInfo", "0", "solverInfo.dat");
            string originalSolver = File.ReadAllText(solverInfoPath, Encoding.UTF8);
            File.WriteAllText(solverInfoPath, originalSolver.Replace("p_initial", "pressure_init_mystery", StringComparison.Ordinal), Encoding.UTF8);
            AssertContractErrorContains("CFD-HARVEST-COLUMNS", "solverInfo.dat", () =>
                CfdOutputHarvester.HarvestOpenFoam(ofDir, runId, meshHash, ofModel));
            File.WriteAllText(solverInfoPath, originalSolver, Encoding.UTF8);

            // 4. Valid SU2 history.csv harvests cleanly.
            var su2Model = CfdRunPipelineTests.BuildSampleModel(session, CfdBackendKind.Su2);
            WriteValidSu2Outputs(su2Dir);
            var su2Result = CfdOutputHarvester.HarvestSu2(su2Dir, runId, su2Model.ComputeMeshHash(), su2Model);
            Equal(false, su2Result.ResidualSummary.CriterionMet, "no solver log was read, so what was bounded is not known");
            Equal(true, su2Result.FieldEvidence.Count >= 1);

            // 5. Mutated SU2 history.csv header -> fails closed with CFD-HARVEST-COLUMNS naming history.csv!
            string histPath = Path.Combine(su2Dir, "history.csv");
            string originalHist = File.ReadAllText(histPath, Encoding.UTF8);
            File.WriteAllText(histPath, originalHist.Replace("\"CL\"", "\"MysteryLift\"", StringComparison.Ordinal), Encoding.UTF8);
            AssertContractErrorContains("CFD-HARVEST-COLUMNS", "history.csv", () =>
                CfdOutputHarvester.HarvestSu2(su2Dir, runId, su2Model.ComputeMeshHash(), su2Model));
        }
        finally
        {
            if (Directory.Exists(ofDir)) Directory.Delete(ofDir, recursive: true);
            if (Directory.Exists(su2Dir)) Directory.Delete(su2Dir, recursive: true);
        }
    }

    private static void Harvester_BoundingAndWssAbsence()
    {
        string ofDir = Path.Combine(Path.GetTempPath(), "cfdw-harv-wss-" + Guid.NewGuid().ToString("N"));
        try
        {
            using var session = CfdRunPipelineTests.OpenDefault();
            var model = CfdRunPipelineTests.BuildSampleModel(session, CfdBackendKind.OpenFoamEsi);
            CfdRunFakes.WriteValidOpenFoamOutputs(ofDir, "500", includeWallShearStress: false);

            // Turbulence bounding in solver log fails DR-F2-1 part 3!
            string boundingLog = "Time = 490\nbounding nuTilda, min: -1e-6 max: 0.01 average: 0.001\nExecutionTime = 9 s  ClockTime = 9 s\nTime = 500\nExecutionTime = 10 s  ClockTime = 10 s\nEnd\n";
            var res = CfdOutputHarvester.HarvestOpenFoam(ofDir, Guid.NewGuid().ToString("D"), model.ComputeMeshHash(), model, boundingLog);
            Equal(false, res.ResidualSummary.CriterionMet);
            Equal(true, res.ResidualSummary.TurbulenceBoundingCountInWindow >= 1);

            // G-02: the patterns against a live v2512 log of the reference wing (200 iterations, docs/proof/stop-run-timing).
            string live = File.ReadAllText(Path.Combine(StripFixtureTests.RepoRoot(), "docs", "proof", "stop-run-timing", "wing-solver-log-excerpt.txt"));
            Directory.Delete(ofDir, recursive: true);
            CfdRunFakes.WriteValidOpenFoamOutputs(ofDir, "200", includeWallShearStress: false);
            int? Count(string log) => CfdOutputHarvester.HarvestOpenFoam(ofDir, Guid.NewGuid().ToString("D"), model.ComputeMeshHash(), model, log)
                .ResidualSummary.TurbulenceBoundingCountInWindow;
            Equal<int?>(0, Count(live), "the live log is read to iteration 200 and nothing was bounded");
            Equal<int?>(1, Count(live.Replace("Time = 200\n", "Time = 200\nbounding nuTilda, min: -1e-6 max: 0.01 average: 0.001\n", StringComparison.Ordinal)), "a bounded iteration");
            Equal<int?>(null, Count(live[..live.IndexOf("Time = 200\n", StringComparison.Ordinal)]), "the live log without its last iteration");
            Equal<int?>(null, Count(""), "an empty log is not a log without bounding");

            // Missing wallShearStress.dat -> HasWallShearStress == false and SeparationCriterion == null (VIZ invariant!).
            Equal(false, res.HasWallShearStress);
            foreach (var ev in res.FieldEvidence)
            {
                Equal(false, ev.HasWallShearStress);
                Equal<string?>(null, ev.SeparationCriterion);
            }
        }
        finally
        {
            if (Directory.Exists(ofDir)) Directory.Delete(ofDir, recursive: true);
        }
    }

    /// <summary>
    /// FR-069: v2512's yPlus.dat has min, max and average only. The design's p95 is area-weighted, read from the face values and
    /// face area vectors the case samples; a run without that sample keeps the max, which can only fail it.
    /// </summary>
    private static void Harvester_YPlusP95AreaWeighted()
    {
        string ofDir = Path.Combine(Path.GetTempPath(), "cfdw-harv-yplus-" + Guid.NewGuid().ToString("N"));
        try
        {
            using var session = CfdRunPipelineTests.OpenDefault();
            var model = CfdRunPipelineTests.BuildSampleModel(session, CfdBackendKind.OpenFoamEsi);
            CfdRunFakes.WriteValidOpenFoamOutputs(ofDir, "500");
            HarvestResult Harvest() => CfdOutputHarvester.HarvestOpenFoam(ofDir, Guid.NewGuid().ToString("D"), model.ComputeMeshHash(), model);
            Equal<double?>(0.95, Harvest().YPlusP95);
            Equal<string?>(YPlusP95Bases.Max, Harvest().YPlusP95Basis);

            // The layout v2512 wrote for run 4a45403d's wing. Areas 93, 3, 3 and 1: 94 % of the area is at or below 0.33 and 97 % at
            // or below 0.4, so p95 is 0.4; by face count it would be the max.
            string Sample(string top) => "# yPlus  FACE_DATA 4\n# x y z  yPlus  area_x area_y area_z\n" +
                "0 0.1 0 0.33 55.8 74.4 0\n0 0.1 1 0.4 1.8 0 -2.4\n0 0.1 2 " + top + " 3 0 0\n0 0.1 3 0.12 0 0 1\n";
            string Dir(string time) => Directory.CreateDirectory(Path.Combine(ofDir, "postProcessing", "wingYPlus", time)).FullName;

            // A sample from another time than yPlus.dat's last row is not that field's.
            File.WriteAllText(Path.Combine(Dir("400"), "yPlus_wing.raw"), Sample("0.95"), Encoding.UTF8);
            Equal<double?>(0.95, Harvest().YPlusP95);

            string file = Path.Combine(Dir("500"), "yPlus_wing.raw");
            File.WriteAllText(file, Sample("0.95"), Encoding.UTF8);
            var res = Harvest();
            Equal<double?>(0.4, res.YPlusP95);
            Equal<string?>(YPlusP95Bases.AreaWeighted, res.YPlusP95Basis);
            Equal<double?>(0.95, res.YPlusMax);

            // Fail closed: a sample that misses the peak face, and one without the area vectors.
            File.WriteAllText(file, Sample("0.9"), Encoding.UTF8);
            AssertContractErrorContains("CFD-HARVEST-COLUMNS", "yPlus_wing.raw", () => Harvest());
            File.WriteAllText(file, Sample("0.95").Replace("0 0.1 1 0.4 1.8 0 -2.4\n", "", StringComparison.Ordinal), Encoding.UTF8);
            AssertContractErrorContains("CFD-HARVEST-COLUMNS", "yPlus_wing.raw", () => Harvest());
            File.WriteAllText(file, Sample("0.95").Replace("area_x", "nx", StringComparison.Ordinal), Encoding.UTF8);
            AssertContractErrorContains("CFD-HARVEST-COLUMNS", "yPlus_wing.raw", () => Harvest());
        }
        finally
        {
            if (Directory.Exists(ofDir)) Directory.Delete(ofDir, recursive: true);
        }
    }

    private const string HistoryHeader = "Inner_Iter,rms[P],CL,CD,CMy,CMz\n";
    private const string HistoryRow = "0,-2,0.5,0.01,-0.125,0.25\n";

    private static void WithSu2Case(Action<string, TypedCaseModel> test)
    {
        string dir = Directory.CreateTempSubdirectory("cfdw-su2-").FullName;
        try
        {
            using var session = CfdRunPipelineTests.OpenDefault();
            test(dir, CfdRunPipelineTests.BuildSampleModel(session, CfdBackendKind.Su2));
        }
        finally { Directory.Delete(dir, recursive: true); }
    }

    private static HarvestResult Harvest(string dir, TypedCaseModel model, string? log = null) =>
        CfdOutputHarvester.HarvestSu2(dir, Guid.NewGuid().ToString("D"), model.ComputeMeshHash(), model, log);

    private static void Su2WingPitch() => WithSu2Case((dir, model) =>
    {
        string path = Path.Combine(dir, "history.csv");
        File.WriteAllText(path, HistoryHeader + HistoryRow);
        var result = Harvest(dir, model);
        Equal(-0.125, result.ResidualSummary.CmWindowMean);
        Equal("CL,CD,CMy", string.Join(",", result.FieldEvidence.Single().Fields));
        File.WriteAllText(path, "Inner_Iter,rms[P],CL,CD,CMz\n0,-2,0.5,0.01,0.25\n");
        AssertContractErrorContains("CFD-HARVEST-COLUMNS", "CMy", () => Harvest(dir, model));
        File.WriteAllText(path, "Inner_Iter,rms[P],CL,CD,CMy,CMy\n" + HistoryRow);
        AssertContractErrorContains("CFD-HARVEST-COLUMNS", "history.csv", () => Harvest(dir, model));
        var section = model with { Mesh = model.EffectiveMesh with { Mesher = MeshGenerator.SectionCGrid } };
        // Use the wing's hash. Hashing the mesher-only section would reject it before the harvester sees it.
        AssertContractErrorContains("CFD-BACKEND-UNSUPPORTED", "section", () =>
            CfdOutputHarvester.HarvestSu2(dir, Guid.NewGuid().ToString("D"), model.ComputeMeshHash(), section));
    });

    private const int HistoryLimit = 16 * 1024 * 1024;

    private static void Su2ByteLimit() => WithSu2Case((dir, model) =>
    {
        string path = Path.Combine(dir, "history.csv");
        // Include the UTF-8 preamble in the count. The final row is one long line.
        string csv = HistoryHeader + HistoryRow.TrimEnd();
        File.WriteAllText(path, csv.PadRight(HistoryLimit - Encoding.UTF8.GetPreamble().Length), Encoding.UTF8);
        Equal((long)HistoryLimit, new FileInfo(path).Length);
        var result = Harvest(dir, model);
        Equal(-0.125, result.ResidualSummary.CmWindowMean);
        Equal(Identity.Blake3(File.ReadAllBytes(path)), result.FieldEvidence.Single().ArtifactHash);
        File.AppendAllText(path, " ");
        AssertContractErrorContains("CFD-HARVEST-SIZE", "16 MiB", () => Harvest(dir, model));
        // Size wins even over a malformed header and no line break.
        File.WriteAllText(path, new string('x', HistoryLimit + 1));
        AssertContractErrorContains("CFD-HARVEST-SIZE", "16 MiB", () => Harvest(dir, model, "End\n"));
    });

    // The length at open is stale. Reads supply the bytes appended by the writer.
    private sealed class GrowingHistory(int size) : MemoryStream(new byte[size])
    {
        public override long Length => 12;
    }

    private static void Su2GrowingHistory()
    {
        using var exact = new GrowingHistory(HistoryLimit);
        Equal(HistoryLimit, CfdOutputHarvester.ReadSu2History(exact).Length);
        using var over = new GrowingHistory(HistoryLimit + 100);
        AssertContractErrorContains("CFD-HARVEST-SIZE", "history.csv", () => CfdOutputHarvester.ReadSu2History(over));
        Equal(HistoryLimit + 1L, over.Position);
    }

    private static void Su2Nonfinite() => WithSu2Case((dir, model) =>
    {
        string path = Path.Combine(dir, "history.csv");
        foreach (string row in new[] { "NaN,-2,0.5,0.01,0,0", "0,-2,0.5,0.01,Infinity,0", "0,-2,0.5,0.01,0,-Infinity", "0,-2,1e999,0.01,0,0" })
        {
            File.WriteAllText(path, HistoryHeader + row);
            AssertContractErrorContains("CFD-HARVEST-COLUMNS", "history.csv", () => Harvest(dir, model));
        }
        File.WriteAllText(path, HistoryHeader + "0,-2,1e308,0.01,0,0\n1,-3,1e308,0.01,0,0\n");
        AssertContractErrorContains("CFD-RESIDUAL-INVALID", "finite", () => Harvest(dir, model));
        File.WriteAllText(path, HistoryHeader + "0,1e308,0.5,0.01,0,0\n1,-1e308,0.5,0.01,0,0\n");
        AssertContractErrorContains("CFD-RESIDUAL-INVALID", "finite", () => Harvest(dir, model));
    });

    private const string Su2Warning = "convergence not judged · forces compared with nothing · mesh not proven";

    private static void Su2ForceHistories() => WithSu2Case((dir, model) =>
    {
        // stop.py rejects the alternating lift (half-band 0.0001 > 0.000060) and accepts the flat trace.
        // Both meet the product bands with four complete 200-row windows and a clean OpenFOAM-style log.
        foreach (double amplitude in new[] { 0.0001, 0.0 })
        {
            var cl = Enumerable.Range(0, 800).Select(i => 0.5 + (i % 2 == 0 ? amplitude : -amplitude)).ToArray();
            var cd = Enumerable.Repeat(0.01, 800).ToArray();
            var prior = CfdRunStateMachine.EvaluateResiduals(new ResidualWindowInput(
                new Dictionary<string, (double, double)> { ["rms[P]"] = (1, 1e-4) }, cl, cd, cd, 200));
            Equal(true, prior.CriterionMet);
            Equal(amplitude == 0, prior.ClHalfBandUi <= 6e-5);
            string csv = HistoryHeader + string.Concat(cl.Select((v, i) =>
                string.Create(CultureInfo.InvariantCulture, $"{i},{(i == 0 ? -1 : -5)},{v:R},0.01,-0.125,0\n")));
            File.WriteAllText(Path.Combine(dir, "history.csv"), csv);
            var result = Harvest(dir, model, "Time = 800\nExecutionTime = 1 s\nEnd\n");
            Equal(false, result.ResidualSummary.CriterionMet);
            Equal(Su2Warning, CfdRunStateMachine.CriterionShortfall(result.ResidualSummary, result.SolverLogReadTo));
        }
    });

    private static void Su2SectionNeverInBand()
    {
        using var session = CfdRunPipelineTests.OpenDefault();
        var reference = CfdSectionReferences.ExampleRootXfoil;
        var water = WaterTable.At(OperatingPoints.DefaultTemperatureC, OperatingPoints.SaltSalinityGPerKg);
        foreach (var backend in new[] { CfdBackendKind.OpenFoamEsi, CfdBackendKind.Su2 })
        {
            var model = CfdRunPipelineTests.BuildSampleModel(session, backend) with { Water = water };
            var run = CfdRunFakes.LegacyCompleted(model, reference.Cl, reference.Cd);
            session.RecordCfdRun(CfdRunRecords.Seal(run with
            {
                Section = new CfdSectionSummary("root", 0, 0.12, 0.012, 0, reference.DatBlake3, reference.Recipe)
            }));
        }
        using var reopened = new AuthoringSession();
        reopened.Reopen(session.SaveImage());
        var runs = reopened.ReadCfdLedger().Runs;
        var foam = runs.Single(r => r.Run.BackendPin.Backend == "openfoam-esi").Run;
        var su2 = runs.Single(r => r.Run.BackendPin.Backend == "su2").Run;
        Equal(true, CfdSectionReferences.Compare(foam) is { ClInBand: true, CdInBand: true });
        Equal(true, su2.ResidualSummary!.CriterionMet && su2.MeshGate!.Passed);
        Equal(false, CfdSectionReferences.IsComparable(su2), "SU2 section comparable");
        Equal(true, CfdSectionReferences.Compare(su2) is null);
    }

    private static void Su2OutsideOpenFoamCurve()
    {
        using var session = CfdRunPipelineTests.OpenDefault();
        var units = UnitPreferences.RiderDefault(Units.Metric);
        var foam = CfdRunFakes.LegacyCompleted(CfdRunPipelineTests.BuildSampleModel(session));
        session.RecordCfdRun(foam);
        session.RecordCfdRun(CfdRunFakes.LegacyCompleted(CfdRunPipelineTests.BuildSampleModel(session, CfdBackendKind.Su2), cl: 9));
        session.RecordCfdRun(CfdRunFakes.LegacyCompleted(CfdRunPipelineTests.BuildSampleModel(session, CfdBackendKind.Su2, speed: 9)));
        using var reopened = new AuthoringSession();
        reopened.Reopen(session.SaveImage());
        var samples = ResultsService.ProjectWorkspace(reopened).Samples;
        foreach (var chart in new[]
        {
            ResultsPerformanceChartBuilder.BuildForSession(reopened, "cfd", units),
            ResultsPerformanceChartBuilder.BuildFromUnifiedSamples(samples, "cfd", foam.Reference.SRef, foam.Water, units)
        })
        {
            Equal(1, chart.TableRows.Count, "OpenFOAM curve point count");
            Equal(foam.RunId, chart.TableRows.Single().RunId, "newer SU2 point replaced OpenFOAM");
            Equal(true, chart.SourceTierBadge!.Contains("SU2 excluded", StringComparison.Ordinal));
        }
        using var only = CfdRunPipelineTests.OpenDefault();
        only.RecordCfdRun(CfdRunFakes.LegacyCompleted(CfdRunPipelineTests.BuildSampleModel(only, CfdBackendKind.Su2)));
        var empty = ResultsPerformanceChartBuilder.BuildForSession(only, "cfd", units);
        Equal(0, empty.TableRows.Count);
        Equal(true, empty.UnavailableReason?.Contains("SU2 excluded", StringComparison.Ordinal) == true);
    }

    private static void Su2RestartFromConfig() => WithSu2Case((dir, model) =>
    {
        var files = Su2CaseEmitter.EmitConfigFiles(model);
        foreach (var file in files) File.WriteAllText(Path.Combine(dir, file.Key), file.Value);
        string hash = CfdOutputHarvester.ComputeFileBlake3(Path.Combine(dir, "cfdw-manifest.json"));
        string name = files["case.cfg"].Split('\n').FirstOrDefault(line => line.StartsWith("RESTART_FILENAME=", StringComparison.Ordinal))
            ?.Split('=')[1].Trim() ?? "restart.dat";
        File.WriteAllText(Path.Combine(dir, name), "checkpoint");
        var result = CfdOutputHarvester.ValidateCheckpoint(dir, hash, CfdBackendKind.Su2);
        Equal(true, result.Valid, $"SU2 wrote {name}. {result.FailureReason}");
    });

    private static void Su2Reopen()
    {
        using var session = CfdRunPipelineTests.OpenDefault();
        // Legacy records have no drift estimates. Keep their seals and the earlier OpenFOAM wording.
        CfdRunRecord Save(CfdBackendKind backend)
        {
            var run = CfdRunFakes.LegacyCompleted(CfdRunPipelineTests.BuildSampleModel(session, backend));
            session.RecordCfdRun(run);
            return run;
        }
        var foam = Save(CfdBackendKind.OpenFoamEsi);
        var su2 = Save(CfdBackendKind.Su2);
        using var reopened = new AuthoringSession();
        reopened.Reopen(session.SaveImage());
        var ledger = reopened.ReadCfdLedger();
        foreach (var original in new[] { foam, su2 })
        {
            var saved = ledger.Runs.Single(item => item.Run.RunId == original.RunId);
            Equal(CfdRecordIntegrity.Intact, saved.Integrity);
            Equal(original.ContentHash, saved.Run.ContentHash);
            Equal(true, saved.Run.ResidualSummary!.CriterionMet && saved.Run.MeshGate!.Passed);
        }
        var views = CfdRunProjection.ProjectLedger(ledger);
        var old = views.Single(v => v.RunId == foam.RunId);
        Equal(true, old.ConvergedLabel?.Contains("remaining drift not checked", StringComparison.Ordinal) == true);
        Equal("Completed", old.StateDisplay);
        var wing = views.Single(v => v.RunId == su2.RunId);
        Equal<bool?>(null, wing.MeshGatePassed);
        Equal(false, wing.ResidualSummary!.CriterionMet);
        Equal(true, wing.ResidualSummary.Su2Unjudged);
        Equal(0.5, wing.ResidualSummary.ClWindowMean);
        Equal<string?>(null, wing.ConvergedLabel);
        Equal(true, wing.StateDisplay.Contains(Su2Warning, StringComparison.Ordinal));
        var sample = ResultsService.ProjectWorkspace(reopened).Samples.Single(s => s.RunId == su2.RunId);
        Equal(wing.StateDisplay, sample.StatusLabel);
        Equal(wing.StateDisplay, sample.EvidenceLabel);
        Equal(wing.StateDisplay, sample.Provenance.EvidenceLabel);
        Equal(3, sample.TableTwin.Rows.Count);
        foreach (var row in sample.TableTwin.Rows) Equal(Su2Warning, row.StatusFlag);
    }

    internal static void WriteValidSu2Outputs(string caseDir)
    {
        Directory.CreateDirectory(caseDir);
        var sb = new StringBuilder();
        sb.AppendLine("\"Inner_Iter\",\"rms[P]\",\"rms[U]\",\"CL\",\"CD\",\"CMy\",\"CMz\"");
        for (int i = 0; i < 840; i++)
        {
            double rmsP = i == 0 ? 0.0 : -4.0;
            double rmsU = i == 0 ? 0.0 : -4.2;
            double cl = 0.415 + (i % 2 == 0 ? 1e-4 : -1e-4);
            double cd = 0.0182 + (i % 2 == 0 ? 2e-5 : -2e-5);
            sb.AppendLine(string.Create(CultureInfo.InvariantCulture, $"{i},{rmsP:G17},{rmsU:G17},{cl:G17},{cd:G17},-0.039,0.12"));
        }
        File.WriteAllText(Path.Combine(caseDir, "history.csv"), sb.ToString(), Encoding.UTF8);
    }

    private static void AssertContractErrorContains(string expectedCode, string expectedSubstring, Action action)
    {
        try { action(); }
        catch (ContractError ex)
        {
            Equal(expectedCode, ex.Code);
            Equal(true, (ex.Reason ?? "").Contains(expectedSubstring, StringComparison.Ordinal),
                $"Expected reason containing '{expectedSubstring}', got '{ex.Reason}'");
            return;
        }
        throw new InvalidOperationException("Expected ContractError " + expectedCode);
    }
}
