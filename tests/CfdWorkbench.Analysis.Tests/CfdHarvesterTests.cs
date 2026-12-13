using System.Globalization;
using System.Text;
using CfdWorkbench.Analysis.CfdRun;
using CfdWorkbench.Core;
using CfdWorkbench.Core.CfdRun;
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
        Check("Harvester_DrF21_BoundingAndWallShearStressAbsence", Harvester_BoundingAndWssAbsence);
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
            WriteValidOpenFoamOutputs(ofDir, "500");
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
            Equal(true, surface.Any(e => e.SeparationCriterion == "skin-friction-line convergence"));
        }
        finally
        {
            if (Directory.Exists(ofDir)) Directory.Delete(ofDir, recursive: true);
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
            WriteValidOpenFoamOutputs(ofDir, "500");
            var res = CfdOutputHarvester.HarvestOpenFoam(ofDir, Guid.NewGuid().ToString("D"), model.ComputeMeshHash(), model,
                solverLog: "Time = 499\nTime = 500\n\nEnd\n");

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
            WriteValidOpenFoamOutputs(dir, "500");
            string[] history = File.ReadAllLines(Path.Combine(StripFixtureTests.RepoRoot(), "tests", "CfdWorkbench.Analysis.Tests",
                "Fixtures", "cfd", "forceCoeffs-fr074-medium-v2512.dat"));
            ResidualSummary StoppedAt(int iteration)
            {
                File.WriteAllLines(Path.Combine(dir, "postProcessing", "forceCoeffs", "0", "coefficient.dat"), history.Take(2 + iteration));
                return CfdOutputHarvester.HarvestOpenFoam(dir, Guid.NewGuid().ToString("D"), model.ComputeMeshHash(), model).ResidualSummary;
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
            WriteValidOpenFoamOutputs(ofDir, "500");
            var ofResult = CfdOutputHarvester.HarvestOpenFoam(ofDir, runId, meshHash, ofModel, solverLog: "Iteration 500 clean\n");
            Equal(true, ofResult.ResidualSummary.CriterionMet);
            Equal(true, ofResult.HasWallShearStress);
            Equal(true, ofResult.YPlusP95 is <= 1.0);
            Equal(true, ofResult.YPlusMax is <= 2.0);
            Equal("500", ofResult.FinalTimeDirectory);
            Equal(true, ofResult.FieldEvidence.Count >= 1);
            Equal(true, ofResult.FieldEvidence[0].HasWallShearStress);
            Equal("skin-friction-line convergence", ofResult.FieldEvidence[0].SeparationCriterion);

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
            Equal(true, su2Result.ResidualSummary.CriterionMet);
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
            WriteValidOpenFoamOutputs(ofDir, "500", includeWallShearStress: false);

            // Turbulence bounding in solver log fails DR-F2-1 part 3!
            string boundingLog = "Time = 490\nbounding nuTilda, min: -1e-6 max: 0.01 average: 0.001\nTime = 500\nEnd\n";
            var res = CfdOutputHarvester.HarvestOpenFoam(ofDir, Guid.NewGuid().ToString("D"), model.ComputeMeshHash(), model, boundingLog);
            Equal(false, res.ResidualSummary.CriterionMet);
            Equal(true, res.ResidualSummary.TurbulenceBoundingCountInWindow >= 1);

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
            WriteValidOpenFoamOutputs(ofDir, "500");
            HarvestResult Harvest() => CfdOutputHarvester.HarvestOpenFoam(ofDir, Guid.NewGuid().ToString("D"), model.ComputeMeshHash(), model);
            Equal<double?>(0.95, Harvest().YPlusP95);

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

    internal static void WriteValidOpenFoamCheckpoint(string caseDir, string timeDir)
    {
        string tPath = Path.Combine(caseDir, timeDir);
        Directory.CreateDirectory(tPath);
        foreach (string field in new[] { "U", "p", "nuTilda" })
        {
            File.WriteAllText(Path.Combine(tPath, field),
                $"FoamFile\n{{\n    version 2.0;\n    format ascii;\n    class volScalarField;\n    object {field};\n}}\ninternalField uniform 0;\n",
                Encoding.UTF8);
        }
    }

    internal static void WriteValidOpenFoamOutputs(string caseDir, string timeDir, bool includeWallShearStress = true)
    {
        WriteValidOpenFoamCheckpoint(caseDir, timeDir);
        if (!File.Exists(Path.Combine(caseDir, "cfdw-manifest.json")))
            File.WriteAllText(Path.Combine(caseDir, "cfdw-manifest.json"), "[\"system/controlDict\"]\n", Encoding.UTF8);

        // forceCoeffs
        string fcDir = Path.Combine(caseDir, "postProcessing", "forceCoeffs", "0");
        Directory.CreateDirectory(fcDir);
        var fc = new StringBuilder();
        fc.AppendLine("# Force coefficients");
        fc.AppendLine("# Time\tCd\tCs\tCl\tCmRoll\tCmPitch\tCmYaw");
        for (int i = 1; i <= 840; i++)   // the drift check reads four 200-iteration windows
        {
            double cl = 0.412 + (i % 2 == 0 ? 1.0e-4 : -1.0e-4);
            double cd = 0.0184 + (i % 2 == 0 ? 2.0e-5 : -2.0e-5);
            fc.AppendLine(string.Create(CultureInfo.InvariantCulture, $"{i / 1.68:0.#####}\t{cd:G17}\t0.0\t{cl:G17}\t0.0\t-0.041\t0.0"));
        }
        File.WriteAllText(Path.Combine(fcDir, "coefficient.dat"), fc.ToString(), Encoding.UTF8);

        // solverInfo
        string siDir = Path.Combine(caseDir, "postProcessing", "solverInfo", "0");
        Directory.CreateDirectory(siDir);
        var si = new StringBuilder();
        si.AppendLine("# Solver information");
        si.AppendLine("# Time\tU_solver\tUx_initial\tUx_final\tUx_iters\tUy_initial\tUy_final\tUy_iters\tUz_initial\tUz_final\tUz_iters\tU_converged\tp_solver\tp_initial\tp_final\tp_iters\tp_converged\tnuTilda_solver\tnuTilda_initial\tnuTilda_final\tnuTilda_iters\tnuTilda_converged");
        si.AppendLine("1\tsmoothSolver\t0.8\t0.4\t5\t0.5\t0.2\t5\t0.6\t0.3\t5\tfalse\tGAMG\t0.5\t0.2\t10\tfalse\tsmoothSolver\t0.2\t0.1\t5\tfalse");
        si.AppendLine("500\tsmoothSolver\t2.0e-4\t1.0e-4\t2\t1.0e-4\t5.0e-5\t2\t1.5e-4\t7.0e-5\t2\ttrue\tGAMG\t2.0e-4\t1.0e-4\t3\ttrue\tsmoothSolver\t4.0e-5\t2.0e-5\t2\ttrue");
        File.WriteAllText(Path.Combine(siDir, "solverInfo.dat"), si.ToString(), Encoding.UTF8);

        // yPlus
        string ypDir = Path.Combine(caseDir, "postProcessing", "yPlus", "0");
        Directory.CreateDirectory(ypDir);
        File.WriteAllText(Path.Combine(ypDir, "yPlus.dat"),
            // The header as OpenFOAM v2512 writes it (run ee51b577, the 2D-section valid case): no p95 column.
            "# y+ ()         \n# Time          \tpatch           \tmin             \tmax             \taverage         \n500\twing\t0.12\t0.95\t0.45\n",  // max 0.95: the harvester takes p95 from the max when no p95 column exists
            Encoding.UTF8);

        // wallShearStress
        if (includeWallShearStress)
        {
            string wssDir = Path.Combine(caseDir, "postProcessing", "wallShearStress", "0");
            Directory.CreateDirectory(wssDir);
            File.WriteAllText(Path.Combine(wssDir, "wallShearStress.dat"),
                // The header as OpenFOAM v2512 writes it (run ee51b577): min and max only, no integral column.
                "# Wall shear stress\n# Time          \tpatch           \tmin             \tmax             \n500\twing\t(-5 0 0)\t(20 0 0)\n",
                Encoding.UTF8);
        }

        // wingSurface sample
        string surfDir = Path.Combine(caseDir, "postProcessing", "wingSurface", timeDir);
        Directory.CreateDirectory(surfDir);
        string surfHeader = includeWallShearStress
            ? "# x y z p Cp wallShearStress\n0.01 0.1 0.005 -1200.0 -1.84 14.2\n0.05 0.2 0.002 650.0 1.00 8.5\n"
            : "# x y z p Cp\n0.01 0.1 0.005 -1200.0 -1.84\n0.05 0.2 0.002 650.0 1.00\n";
        File.WriteAllText(Path.Combine(surfDir, "wing.raw"), surfHeader, Encoding.UTF8);
    }

    internal static void WriteValidSu2Outputs(string caseDir)
    {
        Directory.CreateDirectory(caseDir);
        var sb = new StringBuilder();
        sb.AppendLine("\"Inner_Iter\",\"rms[P]\",\"rms[U]\",\"CL\",\"CD\",\"CMz\"");
        for (int i = 0; i < 840; i++)
        {
            double rmsP = i == 0 ? 0.0 : -4.0;
            double rmsU = i == 0 ? 0.0 : -4.2;
            double cl = 0.415 + (i % 2 == 0 ? 1e-4 : -1e-4);
            double cd = 0.0182 + (i % 2 == 0 ? 2e-5 : -2e-5);
            sb.AppendLine(string.Create(CultureInfo.InvariantCulture, $"{i},{rmsP:G17},{rmsU:G17},{cl:G17},{cd:G17},-0.039"));
        }
        File.WriteAllText(Path.Combine(caseDir, "history.csv"), sb.ToString(), Encoding.UTF8);
        File.WriteAllText(Path.Combine(caseDir, "restart_flow.dat"), "SU2_RESTART_BINARY_PLACEHOLDER\n", Encoding.UTF8);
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
