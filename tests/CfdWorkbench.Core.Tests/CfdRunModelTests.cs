using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using CfdWorkbench.Core;
using CfdWorkbench.Core.CfdRun;
using static CfdWorkbench.Core.Tests.IdentityTests;

namespace CfdWorkbench.Core.Tests;

/// <summary>
/// Red-first pure Core tests for Area 5 CFD Run Pipeline (docs/design/cfd-run-pipeline.md §9):
/// TypedCaseModel alpha-imposition &amp; mesh-hash stability, non-finite refusal, deterministic OpenFOAM/SU2
/// emitters honoring foam-dict-lint.py TYPES_ALLOWED, DR-F3-1 A / DR-F2-3 MeshGateEvaluator, 11-state
/// CfdRunStateMachine, DR-F2-1 three-part residual criterion, and LAB-01 three-part Converged label.
/// Strictly zero-I/O (recursive STORE-SUBSET verified).
/// </summary>
internal static class CfdRunModelTests
{
    private static readonly DateTimeOffset FixedUtc = new(2026, 11, 23, 12, 0, 0, TimeSpan.Zero);

    private static readonly HashSet<string> TypesAllowed = new(StringComparer.Ordinal)
    {
        "forceCoeffs", "solverInfo", "yPlus", "surfaces", "wallShearStress",
        "patch", "wall", "empty", "symmetryPlane", "freestreamVelocity",
        "freestreamPressure", "noSlip", "zeroGradient", "inletOutlet", "fixedValue",
        "calculated", "triSurfaceMesh", "box", "cellSet", "hePsiThermo", "symmetry",
        "runTimeControl", "equationInitialResidual", "average"
    };

    internal static void Run()
    {
        Check("TypedCaseModel_InflowAlpha_SameMeshHashAcrossAngles", InflowAlpha_SameMeshHashAcrossAngles);
        Check("TypedCaseModel_NonFiniteOrLocaleComma_RefusedBeforeEmit", NonFiniteOrLocaleComma_RefusedBeforeEmit);
        Check("OpenFoamEmitter_DeterministicAndStrictTypesAllowed", OpenFoamEmitter_DeterministicAndStrictTypesAllowed);
        Check("Su2Emitter_FreeSurfaceOrCavitation_UnsupportedBeforeLeavingPending", Su2Emitter_CapabilityGateAndEmit);
        Check("Su2Emitter_InflowXZ", Su2Inflow);
        Check("Su2Emitter_HalfPlanformOnce", Su2Area);
        Check("Su2Emitter_SaNuFactor", Su2Sa);
        Check("Su2Emitter_HistoryWithoutYPlus", Su2History);
        Check("Su2Emitter_WingSchemeFullSample", Su2WingScheme);
        Check("Su2Emitter_RefusesSst", Su2Sst);
        Check("Su2Emitter_RefusesSection", Su2Section);
        Check("StateMachine_RefusesOverflowInResidualsAndDrift", () =>
        {
            var ratios = new Dictionary<string, (double, double)> { ["p"] = (double.Epsilon, 1) };
            Refuses("CFD-RESIDUAL-INVALID", () => CfdRunStateMachine.EvaluateResiduals(
                new ResidualWindowInput(ratios, [1], [1], [1], 1)));
            Refuses("CFD-RESIDUAL-INVALID", () => CfdRunStateMachine.DriftToCome([0, 0, 0, 1e308], 1, 1e-3));
        });
        Check("Su2Emitter_RefusesViscosityOverflow", () =>
        {
            var model = SampleCase(CfdBackendKind.Su2);
            Refuses("CFD-CASE-NONFINITE", () => Su2CaseEmitter.EmitConfigFiles(model with { Water = model.Water with { Nu = double.MaxValue } }));
        });
        Check("DisciplinePreset_CRe_AdmittedPolarBounds", DisciplinePreset_CRe_AdmittedPolarBounds);
        Check("MeshGate_DrF31A_And_DrF23_ExactBoundaries", MeshGate_ExactBoundaries);
        Check("MeshGate_YPlusP95Basis_CarriedToTheRecord_AbsentWhenUnknown", MeshGate_YPlusP95Basis);
        Check("MeshGate_EvaluatorVersion_RecordedAndLegacyJsonReadsAsZero", MeshGate_EvaluatorVersion);
        Check("MeshGate_SpaldingAllYPlus_Thresholds_T245A10Probe_And_EvaluatorVersion5", MeshGate_SpaldingAllYPlus);
        Check("StructuredCase_CoreRefusal_NamesBothCounts_NullWhenEnoughOrUnknown", StructuredCase_CoreRefusal);
        Check("StateMachine_ElevenStates_And_DrF21_ThreePartCriterion", StateMachine_And_DrF21);
        Check("Criterion_ForcesStillDrifting_NotMet_SettledOnesMet", ForcesStillDrifting_NotMet);
        MeshRouteRuling315Tests.Run();
        GmshRouteTests.Run();
        StructuredWingMeshTests.Run();
        SectionCaseTests.Run();
        CaseRevisionTests.Run();
    }

    private static void InflowAlpha_SameMeshHashAcrossAngles()
    {
        var m0 = SampleCase(alphaDeg: 0.0, speed: 7.5);
        var m4 = SampleCase(alphaDeg: 4.0, speed: 7.5);
        var mSpeed = SampleCase(alphaDeg: 0.0, speed: 9.0);

        // Held geometry & speed across angles share identical meshHash, but differ in runKey!
        Equal(m0.ComputeMeshHash(), m4.ComputeMeshHash());
        Equal(false, string.Equals(m0.ComputeCaseKey(), m4.ComputeCaseKey(), StringComparison.Ordinal));
        Equal(false, string.Equals(m0.ComputeMeshHash(), mSpeed.ComputeMeshHash(), StringComparison.Ordinal));

        // Exact inflow vector (V cos α, 0, V sin α) and wind-axis lift/drag directions.
        var u0 = m0.InflowVelocity();
        Equal(true, Math.Abs(u0.X - 7.5) < 1e-12);
        Equal(true, Math.Abs(u0.Y) < 1e-12);
        Equal(true, Math.Abs(u0.Z) < 1e-12);

        double rad = 4.0 * Math.PI / 180.0;
        var u4 = m4.InflowVelocity();
        Equal(true, Math.Abs(u4.X - 7.5 * Math.Cos(rad)) < 1e-12);
        Equal(true, Math.Abs(u4.Y) < 1e-12);
        Equal(true, Math.Abs(u4.Z - 7.5 * Math.Sin(rad)) < 1e-12);

        var lift = m4.LiftDirection();
        var drag = m4.DragDirection();
        Equal(true, Math.Abs(lift.X - (-Math.Sin(rad))) < 1e-12);
        Equal(true, Math.Abs(lift.Z - Math.Cos(rad)) < 1e-12);
        Equal(true, Math.Abs(drag.X - Math.Cos(rad)) < 1e-12);
        Equal(true, Math.Abs(drag.Z - Math.Sin(rad)) < 1e-12);
    }

    private static void NonFiniteOrLocaleComma_RefusedBeforeEmit()
    {
        var nanAlpha = SampleCase(alphaDeg: double.NaN);
        var infSpeed = SampleCase(speed: double.PositiveInfinity);
        Refuses("CFD-CASE-NONFINITE", () => OpenFoamCaseEmitter.EmitCaseFiles(nanAlpha));
        Refuses("CFD-CASE-NONFINITE", () => OpenFoamCaseEmitter.EmitCaseFiles(infSpeed));
        Refuses("CFD-CASE-NONFINITE", () => Su2CaseEmitter.EmitConfigFiles(nanAlpha));

        // Culture-independence check under a comma-decimal culture (e.g., fr-FR).
        var prior = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fr-FR");
            var ofFiles = OpenFoamCaseEmitter.EmitCaseFiles(SampleCase(alphaDeg: 3.5, speed: 6.25));
            foreach (var (rel, content) in ofFiles)
            {
                if (rel == "cfdw-manifest.json") continue;
                Equal(false, Regex.IsMatch(content, @"\d,\d"));
                Equal(false, content.Contains('\r'));
            }
            var su2Files = Su2CaseEmitter.EmitConfigFiles(SampleCase(backend: CfdBackendKind.Su2, alphaDeg: 3.5, speed: 6.25));
            Equal(false, Regex.IsMatch(su2Files["case.cfg"], @"\d,\d"));
        }
        finally
        {
            CultureInfo.CurrentCulture = prior;
        }
    }

    private static void OpenFoamEmitter_DeterministicAndStrictTypesAllowed()
    {
        var model = SampleCase(alphaDeg: 3.0, speed: 7.0);
        var run1 = OpenFoamCaseEmitter.EmitCaseFiles(model);
        var run2 = OpenFoamCaseEmitter.EmitCaseFiles(model);

        Equal(run1.Count, run2.Count);
        foreach (var (k, v) in run1) Equal(v, run2[k]);

        // Must contain cfdw-manifest.json listing exact 11 SA files.
        Equal(true, run1.ContainsKey("cfdw-manifest.json"));
        var manifest = JsonSerializer.Deserialize<string[]>(run1["cfdw-manifest.json"])!;
        Equal(11, manifest.Length);
        foreach (string rel in manifest) Equal(true, run1.ContainsKey(rel));

        // Mandatory runTimeModifiable false in system/controlDict; zero InfoSwitches in case (lives in M1 HOME controlDict).
        Equal(true, run1["system/controlDict"].Contains("runTimeModifiable false;", StringComparison.Ordinal));
        foreach (var (rel, content) in run1)
        {
            if (rel == "cfdw-manifest.json") continue;
            Equal(false, content.Contains("InfoSwitches", StringComparison.Ordinal));
            Equal(false, content.Contains("allowSystemOperations", StringComparison.Ordinal));
            Equal(false, content.Contains("#codeStream", StringComparison.Ordinal));
            Equal(false, content.Contains("#calc", StringComparison.Ordinal));
            Equal(false, content.Contains("#include", StringComparison.Ordinal));

            // Every `type <v>;` token must stay strictly inside 24-entry TYPES_ALLOWED (zero `type forces;`).
            foreach (Match m in Regex.Matches(content, @"(?:^|[{;}])\s*type\s+([A-Za-z_][\w]*)\s*;", RegexOptions.Multiline))
            {
                string val = m.Groups[1].Value;
                Equal(true, TypesAllowed.Contains(val));
            }
        }

        // FR-066: the solve stops on the harvester's criterion, not on residuals alone. SIMPLE residualControl stopped the
        // 3D wing at iteration 453 with Cl still drifting (CompletedResidualNotMet); the stop rule ANDs every residual with
        // the Cl and Cd window means, each number taken from the case model.
        string control = run1["system/controlDict"];
        Equal(false, run1["system/fvSolution"].Contains("residualControl", StringComparison.Ordinal));
        Equal(true, control.Contains("type            runTimeControl;", StringComparison.Ordinal));
        foreach (string field in new[] { "U", "p", "nuTilda" })
            Equal(true, Regex.IsMatch(control, $@"{field}Residual\s*\{{\s*type\s+equationInitialResidual;\s*fields\s+\({field}\);\s*value\s+1E-05;\s*mode\s+minimum;\s*groupID\s+1;"));
        string window = model.AveragingWindowIterations.ToString(CultureInfo.InvariantCulture);
        foreach (var (coefficient, cap) in new[] { ("Cl", model.ClHalfBandCap), ("Cd", model.CdHalfBandCap) })
            Equal(true, Regex.IsMatch(control, $@"{coefficient}Settled\s*\{{\s*type\s+average;\s*functionObject\s+forceCoeffs;\s*fields\s+\({coefficient}\);\s*tolerance\s+{Regex.Escape((OpenFoamCaseEmitter.StopToleranceShare * cap).ToString("R", CultureInfo.InvariantCulture))};\s*window\s+{window};\s*windowType\s+exact;\s*nIterStartUp\s+{4 * model.AveragingWindowIterations};\s*groupID\s+1;"));
        Equal(5, Regex.Matches(control, @"groupID\s+1;").Count);

        // FR-075: half the cap stopped runs whose Cl still had up to 1.5 caps to go; 0.025 stops them where the harvester accepts.
        Equal(0.025, OpenFoamCaseEmitter.StopToleranceShare);

        // FR-069: y+ on the wall faces, uninterpolated, each with its area vector, so the harvester can area-weight the p95.
        Equal(true, Regex.IsMatch(control, @"wingYPlus\s*\{\s*type\s+surfaces;[^}]*fields\s+\(yPlus\);[^}]*formatOptions\s*\{\s*raw\s*\{\s*normal\s+yes;\s*\}\s*\}[^}]*interpolate\s+false;"));

        // OpenFOAM WallFunction refuses unsupported wall-function BC types cleanly in Wave 10.
        var wfModel = model with { WallTreatment = WallTreatmentKind.WallFunction };
        Refuses("CFD-UNSUPPORTED-BC", () => OpenFoamCaseEmitter.EmitCaseFiles(wfModel));
    }

    private static void Su2Emitter_CapabilityGateAndEmit()
    {
        var freeSurfaceCase = SampleCase(backend: CfdBackendKind.Su2, freeSurface: true);
        var capFree = freeSurfaceCase.CheckCapability(BackendCapability.Su2V850);
        Equal(false, capFree.Supported);
        Equal(true, capFree.Reason!.Contains("SU2", StringComparison.Ordinal));
        Refuses("CFD-UNSUPPORTED-PHYSICS", () => Su2CaseEmitter.EmitConfigFiles(freeSurfaceCase));

        var cavitationCase = SampleCase(backend: CfdBackendKind.Su2, cavitation: true);
        Equal(false, cavitationCase.CheckCapability(BackendCapability.Su2V850).Supported);
        Refuses("CFD-UNSUPPORTED-PHYSICS", () => Su2CaseEmitter.EmitConfigFiles(cavitationCase));

        // State machine transitions Pending -> Unsupported cleanly without leaving Pending to Readiness.
        var pending = CfdRunStateMachine.CreatePending(Guid.NewGuid().ToString("D"), FixedUtc);
        var unsupported = CfdRunStateMachine.AppendEvent([pending], CfdRunState.Unsupported, FixedUtc.AddSeconds(1), "CFD-UNSUPPORTED-PHYSICS", capFree.Reason);
        Equal(CfdRunState.Unsupported, unsupported[^1].State);
        Equal(true, CfdRunStateMachine.IsTerminal(CfdRunState.Unsupported));

        // Valid single-phase SU2 emits deterministic case.cfg + cfdw-manifest.json with HISTORY_OUTPUT.
        var validSu2 = SampleCase(backend: CfdBackendKind.Su2, alphaDeg: 4.0, speed: 6.0);
        var f1 = Su2CaseEmitter.EmitConfigFiles(validSu2);
        var f2 = Su2CaseEmitter.EmitConfigFiles(validSu2);
        Equal(f1["case.cfg"], f2["case.cfg"]);
        Equal(true, f1.ContainsKey("cfdw-manifest.json"));
        Equal(true, f1["case.cfg"].Contains("SOLVER= INC_RANS", StringComparison.Ordinal));
        Equal(true, f1["case.cfg"].Contains("HISTORY_OUTPUT=", StringComparison.Ordinal));
        Equal(true, f1["case.cfg"].Contains("CONV_FILENAME= history", StringComparison.Ordinal));
        Equal(false, f1["case.cfg"].Contains('#'));
    }

    // FR-304. Independent values from docs/proof/su2-wing-run/wing.cfg.in and run.py (7 m/s at 3 degrees).
    private static Dictionary<string, string> Su2Settings(TypedCaseModel model) =>
        Su2CaseEmitter.EmitConfigFiles(model)["case.cfg"].Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(line => line.Split('=', 2, StringSplitOptions.TrimEntries))
            .ToDictionary(pair => pair[0], pair => pair[1], StringComparer.Ordinal);

    private static void Su2Inflow()
    {
        var cfg = Su2Settings(SampleCase(CfdBackendKind.Su2));
        var u = cfg["INC_VELOCITY_INIT"].Trim('(', ')').Split(',').Select(v => double.Parse(v, CultureInfo.InvariantCulture)).ToArray();
        Equal(3, u.Length);
        Equal(true, Math.Abs(u[0] - 6.9904067432820165) <= 1e-14);
        Equal(0.0, u[1]);
        Equal(true, Math.Abs(u[2] - 0.3663516937006068) <= 1e-14);
        Equal(false, cfg.ContainsKey("AOA"));
    }

    private static void Su2Area()
    {
        var model = SampleCase(CfdBackendKind.Su2);
        foreach (var (full, half) in new[] { (0.108, 0.054), (0.25, 0.125) })
        {
            var cfg = Su2Settings(model with { Reference = model.Reference with { SRef = full } });
            Equal(half, double.Parse(cfg["REF_AREA"], CultureInfo.InvariantCulture));
            Equal(0.12, double.Parse(cfg["REF_LENGTH"], CultureInfo.InvariantCulture));
        }
    }

    private static void Su2Sa()
    {
        var model = SampleCase(CfdBackendKind.Su2);
        var cfg = Su2Settings(model);
        Equal("SA", cfg["KIND_TURB_MODEL"]);
        Equal("3", cfg["FREESTREAM_NU_FACTOR"]);
        Equal("5", Su2Settings(model with { ViscosityRatio = 5 })["FREESTREAM_NU_FACTOR"]);
        Equal(false, cfg.ContainsKey("FREESTREAM_TURB2LAMVISCRATIO"));
        Equal("NONE", cfg["SA_OPTIONS"]);
        Equal("NONE", cfg["KIND_TRANS_MODEL"]);
    }

    private static void Su2History()
    {
        var cfg = Su2Settings(SampleCase(CfdBackendKind.Su2));
        Equal(false, cfg.Values.Any(value => value.Contains("YPLUS", StringComparison.Ordinal)));
        Equal("( ITER, RMS_RES, AERO_COEFF, ITER_TIME )", cfg["HISTORY_OUTPUT"]);
        Equal("1", cfg["HISTORY_WRT_FREQ_INNER"]);
        Equal("CSV", cfg["TABULAR_FORMAT"]);
    }

    private static void Su2WingScheme()
    {
        // The proof's seawater has nu = 1.1892e-6. Bind the geometry slots just as run.py does.
        var sample = SampleCase(CfdBackendKind.Su2);
        var model = sample with { Water = sample.Water with { Nu = 1.1892e-6 }, MaxIterations = 4000 };
        var cfg = Su2Settings(model);
        string path = Path.Combine(PlacementTests.RepoRoot(), "docs", "proof", "su2-wing-run", "wing.cfg.in");
        var expected = File.ReadAllText(path).Split('\n').Select(line => line.Split('%')[0].Trim()).Where(line => line.Length > 0)
            .Select(line => line.Split('=', 2, StringSplitOptions.TrimEntries))
            .ToDictionary(pair => pair[0], pair => pair[1], StringComparer.Ordinal);
        // The proof leaves the checkpoint name implicit. The product must name it for its readers.
        expected.Add("RESTART_FILENAME", "restart_flow.dat");
        Equal("", string.Join(", ", expected.Keys.Except(cfg.Keys)), "missing SU2 keys");
        Equal("", string.Join(", ", cfg.Keys.Except(expected.Keys)), "unexpected SU2 keys");
        foreach (var (key, template) in expected)
        {
            // Only these three settings may vary with the iteration budget.
            string value = key switch
            {
                "ITER" or "OUTPUT_WRT_FREQ" => "4000",
                "CONV_STARTITER" => "4001",
                _ => template.Replace("@CHORD@", "0.12", StringComparison.Ordinal).Replace("@AREA@", "0.054", StringComparison.Ordinal)
            };
            if (key == "INC_VELOCITY_INIT")
            {
                static double[] Vector(string text) => text.Trim('(', ')').Split(',').Select(v => double.Parse(v, CultureInfo.InvariantCulture)).ToArray();
                var wanted = Vector(value);
                var actual = Vector(cfg[key]);
                Equal(wanted.Length, actual.Length, key);
                for (int i = 0; i < wanted.Length; i++) Equal(true, Math.Abs(wanted[i] - actual[i]) <= 1e-14, key);
            }
            else if (double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double number))
            {
                double actual = double.Parse(cfg[key], CultureInfo.InvariantCulture);
                Equal(true, Math.Abs(number - actual) <= Math.Abs(number) * 1e-14, $"{key} expected {value}, got {cfg[key]}");
            }
            else Equal(value, cfg[key], key);
        }
        Equal(false, Su2CaseEmitter.EmitConfigFiles(model)["case.cfg"].Contains('\r'));
        Refuses("CFD-UNSUPPORTED-BC", () => Su2CaseEmitter.EmitConfigFiles(model with { WallTreatment = WallTreatmentKind.SpaldingAllYPlus }));
    }

    private static void Su2Sst()
    {
        var model = SampleCase(CfdBackendKind.Su2) with { TurbulenceModel = TurbulenceModelKind.KOmegaSst };
        try { Su2CaseEmitter.EmitConfigFiles(model); }
        catch (ContractError ex)
        {
            Equal("CFD-BACKEND-UNSUPPORTED", ex.Code);
            Equal(true, ex.Reason?.Contains("SST", StringComparison.Ordinal) == true &&
                ex.Reason.Contains("Spalart", StringComparison.Ordinal));
            return;
        }
        throw new InvalidOperationException("SU2 emitted SST.");
    }

    private static void Su2Section()
    {
        var section = SectionCaseTests.SectionModel() with { BackendPin = SampleCase(CfdBackendKind.Su2).BackendPin };
        try { Su2CaseEmitter.EmitConfigFiles(section); }
        catch (ContractError ex)
        {
            Equal("CFD-BACKEND-UNSUPPORTED", ex.Code);
            Equal(true, ex.Reason?.Contains("section", StringComparison.Ordinal) == true);
            return;
        }
        throw new InvalidOperationException("SU2 emitted a wing case for a section.");
    }

    /// <summary>FR-109: the c-re preset shows the admitted polar envelope, Re 5e4 to 1e6 (Ruling 334, Ruling 338 10a).</summary>
    private static void DisciplinePreset_CRe_AdmittedPolarBounds()
    {
        Equal(50_000.0, DisciplinePresets.PolarMinReynolds);
        Equal(1_000_000.0, DisciplinePresets.PolarMaxReynolds);
        Equal(WingDesign.WingBriefCompiler.AdmittedReMin, DisciplinePresets.PolarMinReynolds);
        Equal(WingDesign.WingBriefCompiler.AdmittedReMax, DisciplinePresets.PolarMaxReynolds);
        foreach (var preset in DisciplinePresets.All)
        {
            var row = DisciplinePresets.DefaultConstraints(preset, preset.DefaultClassRulePresetId, preset.DefaultClassRuleVersion, preset.DefaultFrontWingLoadN)
                .Single(r => r.Id == "c-re" && r.Kind == "polar-re-envelope");
            Equal<double?>(50_000.0, row.BoundMin);
            Equal<double?>(1_000_000.0, row.BoundMax);
            Equal<double?>(DisciplinePresets.PolarMinReynolds, row.BoundMin);
            Equal<double?>(DisciplinePresets.PolarMaxReynolds, row.BoundMax);
        }
    }

    private static void MeshGate_ExactBoundaries()
    {
        var goodMetrics = GoodMetrics();
        var wallResolvedOpts = new MeshGateOptions(WallTreatmentKind.WallResolved, MeshKind.UnstructuredOpenFoam, FieldIsStationary: true);

        // Exact passing boundary (70.0, 4.0, 20.0, 0.001, 0.95, 1.0, yPlusP95=1.0, yPlusMax=2.0).
        var boundaryPass = MeshGateEvaluator.EvaluateMeshGate(goodMetrics with
        {
            MaxNonOrthogonalityDeg = 70.0,
            MaxInternalSkewness = 4.0,
            MaxBoundarySkewness = 20.0,
            MinCellDeterminantLayer = 0.001,
            MinCellDeterminantCore = 0.001,
            UpstreamChords = 10.0,
            DownstreamChords = 20.0,
            LayerExpansionRatio = 1.2,
            LayerCoverage20PlusFraction = 0.95,
            LayerCoverage10PlusFraction = 1.0,
            YPlusP95 = 1.0,
            YPlusMax = 2.0
        }, wallResolvedOpts);
        Equal(true, boundaryPass.Passed);
        Equal(false, boundaryPass.IsScreenOnly);
        Equal(0, boundaryPass.Failures.Count);

        // Exact failing boundaries just past each threshold.
        Equal(false, MeshGateEvaluator.EvaluateMeshGate(goodMetrics with { MaxNonOrthogonalityDeg = 70.1 }, wallResolvedOpts).Passed);
        Equal(false, MeshGateEvaluator.EvaluateMeshGate(goodMetrics with { MaxInternalSkewness = 4.1 }, wallResolvedOpts).Passed);
        Equal(false, MeshGateEvaluator.EvaluateMeshGate(goodMetrics with { MaxBoundarySkewness = 20.1 }, wallResolvedOpts).Passed);
        Equal(false, MeshGateEvaluator.EvaluateMeshGate(goodMetrics with { MinCellVolume = 0.0 }, wallResolvedOpts).Passed);
        // The determinant is reported, not gated (Ruling 315 R2): MeshGate_R2_DeterminantReportedBySplit_NotGated.
        Equal(false, MeshGateEvaluator.EvaluateMeshGate(goodMetrics with { LayerCoverage20PlusFraction = 0.949 }, wallResolvedOpts).Passed);
        Equal(false, MeshGateEvaluator.EvaluateMeshGate(goodMetrics with { LayerCoverage10PlusFraction = 0.999 }, wallResolvedOpts).Passed);
        Equal(false, MeshGateEvaluator.EvaluateMeshGate(goodMetrics with { YPlusP95 = 1.01 }, wallResolvedOpts).Passed);
        Equal(false, MeshGateEvaluator.EvaluateMeshGate(goodMetrics with { YPlusMax = 2.01 }, wallResolvedOpts).Passed);
        Equal(false, MeshGateEvaluator.EvaluateMeshGate(goodMetrics with { UpstreamChords = 9.9 }, wallResolvedOpts).Passed);
        Equal(false, MeshGateEvaluator.EvaluateMeshGate(goodMetrics with { DownstreamChords = 19.9 }, wallResolvedOpts).Passed);
        Equal(false, MeshGateEvaluator.EvaluateMeshGate(goodMetrics with { LayerExpansionRatio = 1.21 }, wallResolvedOpts).Passed);

        // Pre-stationary evaluation marks IsScreenOnly = true.
        var screenOnly = MeshGateEvaluator.EvaluateMeshGate(goodMetrics with { YPlusP95 = null, YPlusMax = null },
            new MeshGateOptions(WallTreatmentKind.WallResolved, MeshKind.UnstructuredOpenFoam, FieldIsStationary: false));
        Equal(true, screenOnly.Passed);
        Equal(true, screenOnly.IsScreenOnly);

        // DR-F2-3 wall-function feasibility rejects typical thin hydrofoil boundary layer (Re ~ 7e5).
        var hydrofoil = SampleCase(speed: 7.0);
        var wfHydrofoil = hydrofoil.CheckWallFunctionFeasibility();
        Equal(false, wfHydrofoil.Feasible);
        Equal(true, wfHydrofoil.StackHeight15Meters > wfHydrofoil.BoundaryLayerThicknessMeters);

        // High-Re large chord admits wall functions.
        var shipScale = hydrofoil with
        {
            Reference = new RunReference(100.0, 10.0, 10.0, "frame origin", "body"),
            Op = hydrofoil.Op with { Speed = 15.0 }
        };
        var wfShip = shipScale.CheckWallFunctionFeasibility();
        Equal(true, wfShip.Feasible);
    }

    private static void StateMachine_And_DrF21()
    {
        // All 11 enum states exist.
        Equal(11, Enum.GetValues<CfdRunState>().Length);

        // Legal happy path: Pending -> Readiness -> Meshing -> MeshGate -> Solving -> Harvesting -> Completed.
        var events = new List<CfdRunStateEvent> { CfdRunStateMachine.CreatePending(Guid.NewGuid().ToString("D"), FixedUtc) };
        events = [.. CfdRunStateMachine.AppendEvent(events, CfdRunState.Readiness, FixedUtc.AddSeconds(1))];
        events = [.. CfdRunStateMachine.AppendEvent(events, CfdRunState.Meshing, FixedUtc.AddSeconds(2))];
        events = [.. CfdRunStateMachine.AppendEvent(events, CfdRunState.MeshGate, FixedUtc.AddSeconds(3))];
        events = [.. CfdRunStateMachine.AppendEvent(events, CfdRunState.Solving, FixedUtc.AddSeconds(4))];
        events = [.. CfdRunStateMachine.AppendEvent(events, CfdRunState.Harvesting, FixedUtc.AddSeconds(5))];
        events = [.. CfdRunStateMachine.AppendEvent(events, CfdRunState.Completed, FixedUtc.AddSeconds(6))];
        Equal(7, events.Count);

        // Illegal edges refused deterministically with CFD-STATE-INVALID.
        Equal(false, CfdRunStateMachine.EvaluateTransition(CfdRunState.Pending, CfdRunState.Solving).Legal);
        Equal("CFD-STATE-INVALID", CfdRunStateMachine.EvaluateTransition(CfdRunState.Pending, CfdRunState.Solving).Code);
        Equal(false, CfdRunStateMachine.EvaluateTransition(CfdRunState.Completed, CfdRunState.Solving).Legal);
        Equal(false, CfdRunStateMachine.EvaluateTransition(CfdRunState.Unsupported, CfdRunState.Readiness).Legal);
        Equal(false, CfdRunStateMachine.EvaluateTransition(CfdRunState.Cancelled, CfdRunState.Solving).Legal);
        // Checkpoint resume legal edge: Readiness -> Solving.
        Equal(true, CfdRunStateMachine.EvaluateTransition(CfdRunState.Readiness, CfdRunState.Solving).Legal);

        // DR-F2-1 residual criterion.
        // Four 30-iteration windows, the fewest the drift check reads (FR-075).
        var clWin = Enumerable.Range(0, 120).Select(i => 0.412 + (i % 2 == 0 ? 1e-4 : -1e-4)).ToArray();
        var cdWin = Enumerable.Range(0, 120).Select(i => 0.0184 + (i % 2 == 0 ? 2e-5 : -2e-5)).ToArray();
        var cmWin = Enumerable.Range(0, 120).Select(_ => -0.041).ToArray();
        var eqsPass = new Dictionary<string, (double First, double Final)>
        {
            ["p"] = (0.5, 2.0e-4),
            ["U"] = (0.8, 3.0e-4),
            ["nuTilda"] = (0.2, 5.0e-5)
        };

        var passSummary = CfdRunStateMachine.EvaluateResiduals(new ResidualWindowInput(eqsPass, clWin, cdWin, cmWin, 30, TurbulenceBoundingCountInWindow: 0));
        Equal(true, passSummary.CriterionMet);

        // Part 1 fail: residual ratio > 1e-3.
        var eqsFail = new Dictionary<string, (double First, double Final)>(eqsPass) { ["p"] = (0.5, 6.0e-4) };
        Equal(false, CfdRunStateMachine.EvaluateResiduals(new ResidualWindowInput(eqsFail, clWin, cdWin, cmWin, 30)).CriterionMet);

        // Part 2 fail: Cl half-band > 1e-3.
        var clNoisy = Enumerable.Range(0, 120).Select(i => 0.412 + (i % 2 == 0 ? 2e-3 : -2e-3)).ToArray();
        Equal(false, CfdRunStateMachine.EvaluateResiduals(new ResidualWindowInput(eqsPass, clNoisy, cdWin, cmWin, 30)).CriterionMet);

        // Part 3 fail: turbulence bounding > 0 inside window!
        Equal(false, CfdRunStateMachine.EvaluateResiduals(new ResidualWindowInput(eqsPass, clWin, cdWin, cmWin, 30, TurbulenceBoundingCountInWindow: 1)).CriterionMet);

        // G-02 (Ruling 383): a count that was not recorded is not zero, and it is kept as null; a record saved before keeps its number.
        var unread = CfdRunStateMachine.EvaluateResiduals(new ResidualWindowInput(eqsPass, clWin, cdWin, cmWin, 30, TurbulenceBoundingCountInWindow: null));
        Equal(false, unread.CriterionMet, "an unknown count does not meet the criterion");
        Equal("the solver log was not read past iteration 300", CfdRunStateMachine.CriterionShortfall(unread, 300));
        Equal("the solver log was not read to its end", CfdRunStateMachine.CriterionShortfall(unread), "no iteration to name (COPY-2008)");
        var camel = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
        string json = JsonSerializer.Serialize(unread, camel);
        Equal(true, json.Contains("\"turbulenceBoundingCountInWindow\":null", StringComparison.Ordinal), json);
        Equal<int?>(null, JsonSerializer.Deserialize<ResidualSummary>(json, camel)!.TurbulenceBoundingCountInWindow);
        string saved = JsonSerializer.Serialize(passSummary, camel);
        Equal(true, saved.Contains("\"turbulenceBoundingCountInWindow\":0", StringComparison.Ordinal), "a known count is stored as before: " + saved);
        Equal<int?>(0, JsonSerializer.Deserialize<ResidualSummary>(saved, camel)!.TurbulenceBoundingCountInWindow);
        foreach (string stored in new[] { saved, json })
            Equal(stored, JsonSerializer.Serialize(JsonSerializer.Deserialize<ResidualSummary>(stored, camel), camel), "reading and writing keeps the bytes");

        // LAB-01 three-part Converged label.
        var passedGate = new MeshGateResult(true, "wall-resolved", 53.5, 1.57, 1.57, 6.8e-12, 1.1e-4, 2.2e-5, 1.0, 1.0, [], 0.92, 0.92, false, []);
        string? label = CfdRunStateMachine.FormatConvergedLabel(passSummary, outputsComplete: true, passedGate);
        Equal(true, label is not null);
        Equal(true, label!.StartsWith("Converged: residuals <= ", StringComparison.Ordinal));
        Equal(true, label.Contains("outputs complete", StringComparison.Ordinal));
        Equal(true, label.Contains("grid uncertainty not quantified (single mesh)", StringComparison.Ordinal));

        // Never returns Converged when outputs incomplete or criterion not met, or when what was bounded is not known.
        Equal<string?>(null, CfdRunStateMachine.FormatConvergedLabel(passSummary with { TurbulenceBoundingCountInWindow = null }, outputsComplete: true, passedGate));
        Equal<string?>(null, CfdRunStateMachine.FormatConvergedLabel(passSummary, outputsComplete: false, passedGate));
        var failedSummary = CfdRunStateMachine.EvaluateResiduals(new ResidualWindowInput(eqsPass, clWin, cdWin, cmWin, 30, TurbulenceBoundingCountInWindow: 1));
        Equal<string?>(null, CfdRunStateMachine.FormatConvergedLabel(failedSummary, outputsComplete: true, passedGate));
        // Nor over a failed or missing mesh gate (the post-solve y+ check is part of it).
        Equal<string?>(null, CfdRunStateMachine.FormatConvergedLabel(passSummary, outputsComplete: true, passedGate with { Passed = false }));
        Equal<string?>(null, CfdRunStateMachine.FormatConvergedLabel(passSummary, outputsComplete: true, passedGate with { IsScreenOnly = true }));
        Equal<string?>(null, CfdRunStateMachine.FormatConvergedLabel(passSummary, outputsComplete: true, meshGate: null));
    }

    /// <summary>
    /// FR-075: the half-band says how much a force moves inside the last window, not how far it still has to go. A force
    /// that settles slowly is inside its band long before it is inside its band of the settled value.
    /// </summary>
    private static void ForcesStillDrifting_NotMet()
    {
        const int w = 200;
        var eqs = new Dictionary<string, (double First, double Final)> { ["p"] = (0.5, 2.0e-4) };
        // cl(n) = 0.19 - a exp(-n / tau): after n iterations the window mean is a known distance from 0.19.
        double[] Settling(double a, double tau, int count, double end = 0.19) =>
            [.. Enumerable.Range(1, count).Select(n => end - a * Math.Exp(-n / tau))];
        ResidualSummary Judge(double[] cl, double[] cd, double clCap = 1e-4, double cdCap = 2e-5) =>
            CfdRunStateMachine.EvaluateResiduals(new ResidualWindowInput(eqs, cl, cd, cl, w, ClHalfBandCap: clCap, CdHalfBandCap: cdCap));

        double[] flat = [.. Enumerable.Repeat(0.0133, 1000)];
        // Half-band 9.9e-5, inside the 1e-4 cap, and 5.0e-4 still to come.
        double[] creeping = Settling(0.003, 500, 1000);
        double creepGap = 0.19 - creeping[^w..].Average();
        var drifting = Judge(creeping, flat);
        Equal(true, drifting.ClHalfBandUi <= 1e-4 && creepGap > 3e-4, "the case this criterion missed: inside the band, far from settled");
        Equal(false, drifting.CriterionMet, "a Cl that is still drifting");
        Equal(true, drifting.ClDriftToCome is { } d && d >= creepGap && d <= 5 * creepGap, "the estimate covers the true remaining drift");
        Equal("Cl or Cd still drifting", CfdRunStateMachine.CriterionShortfall(drifting));
        // The drag alone is enough.
        Equal(false, Judge(flat, Settling(0.0006, 500, 1000, 0.0133)).CriterionMet, "a Cd that is still drifting");

        // The same force, solved on until it has settled.
        var settled = Judge(Settling(0.003, 500, 3200), [.. Enumerable.Repeat(0.0133, 3200)]);
        Equal(true, settled.CriterionMet, "a settled force");
        Equal<string?>(null, CfdRunStateMachine.CriterionShortfall(settled));
        Equal<double?>(0.0, settled.CdDriftToCome);

        // A steady climb never settles: no estimate, not met, however small its half-band is against the cap.
        var climb = Judge([.. Enumerable.Range(1, 1000).Select(n => 0.19 + n * 4e-7)], flat);
        Equal(true, climb.ClHalfBandUi <= 1e-4);
        Equal<double?>(null, climb.ClDriftToCome);
        Equal(false, climb.CriterionMet, "a steady climb");
        Equal("Cl or Cd not settling, or too few iterations to tell", CfdRunStateMachine.CriterionShortfall(climb));
        // Fewer than four windows cannot be judged.
        var early = Judge(flat[..799], flat[..799]);
        Equal<double?>(null, early.ClDriftToCome);
        Equal(false, early.CriterionMet, "fewer than four windows");
        Equal(true, Judge(flat[..800], flat[..800]).CriterionMet, "four windows");
        // A step under a thousandth of the cap is settled, whatever its ratio to the last one (a lift of zero is all rounding).
        Equal(true, Judge([.. Enumerable.Range(1, 1000).Select(n => n * 4e-10)], flat).CriterionMet, "rounding is not drift");
        // A force that swings about its value: the larger of its last two steps is the estimate.
        Equal(true, Judge([.. Enumerable.Range(1, 1000).Select(n => 0.19 + 1e-5 * Math.Sin(n / 90.0))], flat).ClDriftToCome is < 1e-4);

        // A force that overshoots and relaxes (the 2D section's Cd does): near the turn its value crosses its window mean, so the
        // stop rule fires, and its steps are small and shrinking, so one estimate reads 0.8 cap with 13 caps still to come
        // (CFD lens F1). The estimate one window back refuses it.
        double[] overshoot = [.. Enumerable.Range(1, 2000).Select(n => 0.19 + 0.03 * Math.Exp(-n / 2000.0) - 0.05 * Math.Exp(-n / 450.0))];
        int stop = Enumerable.Range(CfdRunStateMachine.DriftWindows * w + 3, 1000)
            .First(n => Math.Abs(overshoot[(n - w)..n].Average() - overshoot[n - 1]) <= OpenFoamCaseEmitter.StopToleranceShare * 1e-3);
        double[] steady = [.. Enumerable.Repeat(0.0133, stop)];
        var turned = Judge(overshoot[..stop], steady, clCap: 1e-3, cdCap: 2e-4);
        Equal(true, turned.ClHalfBandUi <= 1e-3 && turned.ClWindowMean - 0.19 > 1e-2, $"stopped at {stop}, inside the band, {turned.ClWindowMean - 0.19:E1} from settled");
        Equal(false, turned.CriterionMet, "a force just past its turn");
        Equal("Cl or Cd still drifting", CfdRunStateMachine.CriterionShortfall(turned));

        // A record saved before this check keeps its label, and the label says what was not checked.
        var gate = new MeshGateResult(true, "wall-resolved", 53.5, 1.57, 1.57, 6.8e-12, 1.1e-4, 2.2e-5, 1.0, 1.0, [], 0.92, 0.92, false, []);
        var old = settled with { ClDriftToCome = null, CdDriftToCome = null };
        Equal(true, CfdRunStateMachine.FormatConvergedLabel(old, outputsComplete: true, gate)!.Contains("remaining drift not checked", StringComparison.Ordinal));
        Equal(false, CfdRunStateMachine.FormatConvergedLabel(settled, outputsComplete: true, gate)!.Contains("drift", StringComparison.Ordinal));
        Equal(false, System.Text.Json.JsonSerializer.Serialize(old).Contains("Drift", StringComparison.OrdinalIgnoreCase), "an old record's bytes do not change");

        // The state's text names the reason; a record without one keeps its text.
        Equal("Completed — residual criterion not met (ran to limit)", CfdRunStateMachine.DisplayString(CfdRunState.CompletedResidualNotMet));
        Equal("Completed — residual criterion not met (Cl or Cd still drifting)",
            CfdRunStateMachine.DisplayString(CfdRunState.CompletedResidualNotMet, "Cl or Cd still drifting"));
    }

    internal static TypedCaseModel SampleCase(
        CfdBackendKind backend = CfdBackendKind.OpenFoamEsi,
        double alphaDeg = 3.0,
        double speed = 7.0,
        bool freeSurface = false,
        bool cavitation = false)
    {
        var inputs = new RunInputs(
            Guid.NewGuid().ToString("D"),
            new string('a', 64),
            [new string('b', 64)],
            "cfdw-cv/2",
            "rule-a/1");
        var reference = new RunReference(0.108, 0.9, 0.12, "frame origin", "body");
        var bounds = new WingBounds(0.0, 0.15, 0.0, 0.45, -0.02, 0.02);
        var water = new WaterRecord(15.0, 35.16504, 1026.021, 1.18831e-6, 1705.1, "ITTC 7.5-02-01-03 Rev 03", new string('c', 64));
        var op = new OperatingPoint(speed, 101325.0, 0.5, "root LE", alphaDeg, null);
        var pin = backend == CfdBackendKind.OpenFoamEsi
            ? new CfdBackendPin("openfoam-esi", "v2512", "wsl2", "_bd2b6720-20260127", new string('d', 64), true)
            : new CfdBackendPin("su2", "v8.5.0", "win-native", "su2-8.5.0", new string('e', 64), true);

        return new TypedCaseModel(
            inputs, reference, bounds, water, op, pin,
            Physics: new PhysicsFlags(RequiresFreeSurface: freeSurface, RequiresCavitation: cavitation, Transient: false));
    }

    /// <summary>FR-079: the wing case's 16 ranks are part of the case, so a computer with fewer cores is refused, in words, before it meshes.</summary>
    private static void StructuredCase_CoreRefusal()
    {
        Equal<string?>(null, StructuredCase.CoreRefusal(StructuredCase.Ranks), "exactly enough");
        Equal<string?>(null, StructuredCase.CoreRefusal(20), "more than enough");
        Equal<string?>(null, StructuredCase.CoreRefusal(null), "an unread count is not a refusal");
        string? words = StructuredCase.CoreRefusal(8);
        Equal(true, words is not null && words.Contains("16", StringComparison.Ordinal) && words.Contains('8'), "names the 16 needed and the 8 found: " + words);
        Equal(false, Regex.IsMatch(words ?? "", @"\b[A-Z]{2,}-\d"), "no internal code in the words");
        Equal(true, StructuredCase.CoreRefusal(0) is not null && StructuredCase.CoreRefusal(15) is not null, "0 and 15 are short");
    }

    /// <summary>FR-072: the gate record says how its y+ p95 was measured; a record without a basis writes no key, so old content hashes hold.</summary>
    private static void MeshGate_YPlusP95Basis()
    {
        var opts = new MeshGateOptions(WallTreatmentKind.WallResolved, MeshKind.UnstructuredOpenFoam, FieldIsStationary: true);
        var plain = MeshGateEvaluator.EvaluateMeshGate(GoodMetrics(), opts);
        Equal<string?>(null, plain.YPlusP95Basis);
        Equal(false, JsonSerializer.Serialize(plain).Contains("YPlusP95Basis", StringComparison.OrdinalIgnoreCase));
        foreach (string basis in new[] { YPlusP95Bases.AreaWeighted, YPlusP95Bases.Max })
        {
            var gate = MeshGateEvaluator.EvaluateMeshGate(GoodMetrics() with { YPlusP95Basis = basis }, opts);
            Equal<string?>(basis, gate.YPlusP95Basis);
            Equal(true, JsonSerializer.Serialize(gate).Contains(basis, StringComparison.Ordinal));
        }
        Equal("area-weighted", YPlusP95Bases.AreaWeighted);
        Equal("max", YPlusP95Bases.Max);
    }

    /// <summary>FR-122: MeshGateEvaluator records an explicit positive EvaluatorVersion; legacy JSON without the field reads as 0.</summary>
    private static void MeshGate_EvaluatorVersion()
    {
        Equal(true, MeshGateEvaluator.CurrentEvaluatorVersion > 0, "CurrentEvaluatorVersion must be positive");
        Equal(MeshGateEvaluator.CurrentEvaluatorVersion, MeshGateEvaluator.EvaluatorVersion, "EvaluatorVersion matches CurrentEvaluatorVersion");

        var opts = new MeshGateOptions(WallTreatmentKind.WallResolved, MeshKind.UnstructuredOpenFoam, FieldIsStationary: true);
        var gate = MeshGateEvaluator.EvaluateMeshGate(GoodMetrics(), opts);
        Equal(MeshGateEvaluator.CurrentEvaluatorVersion, gate.EvaluatorVersion);

        var camel = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
        string json = JsonSerializer.Serialize(gate, camel);
        Equal(true, json.Contains($"\"evaluatorVersion\":{MeshGateEvaluator.CurrentEvaluatorVersion}", StringComparison.Ordinal),
            "serialized gate must record evaluatorVersion: " + json);

        // Legacy JSON saved before FR-122 omits evaluatorVersion and must deserialize as 0, and omit 0 when re-serialized.
        string legacyJson = Regex.Replace(json, @",?""evaluatorVersion""\s*:\s*\d+", "", RegexOptions.CultureInvariant);
        var legacy = JsonSerializer.Deserialize<MeshGateResult>(legacyJson, camel)!;
        Equal(0, legacy.EvaluatorVersion, "legacy gate JSON without evaluatorVersion reads as 0");
        Equal(false, JsonSerializer.Serialize(legacy, camel).Contains("evaluatorVersion", StringComparison.OrdinalIgnoreCase),
            "default 0 evaluatorVersion is omitted so legacy content hashes hold");

        // CfdCheckpointRecord omits null polyMeshHash for legacy compatibility and preserves non-null hash.
        var legacyCp = new CfdCheckpointRecord("500", new string('7', 64), true);
        Equal<string?>(null, legacyCp.PolyMeshHash);
        Equal(false, JsonSerializer.Serialize(legacyCp, camel).Contains("polyMeshHash", StringComparison.OrdinalIgnoreCase));
        var hashedCp = legacyCp with { PolyMeshHash = new string('a', 64) };
        Equal(true, JsonSerializer.Serialize(hashedCp, camel).Contains("\"polyMeshHash\":", StringComparison.Ordinal));
    }

    /// <summary>Ruling 363 §2.2: SpaldingAllYPlus gates stationary y+ at p95 &lt;= 2.0 and max &lt;= 3.5 (EvaluatorVersion 3 on; 5 since Ruling 383, G-09), keeping all geometric rules 1-5 unchanged.</summary>
    private static void MeshGate_SpaldingAllYPlus()
    {
        Equal(5, MeshGateEvaluator.CurrentEvaluatorVersion, "G-09 of Ruling 383 bumps CurrentEvaluatorVersion to 5");
        Equal(2.0, MeshGateEvaluator.SpaldingYPlusP95Limit);
        Equal(3.5, MeshGateEvaluator.SpaldingYPlusMaxLimit);

        var wallResolvedOpts = new MeshGateOptions(WallTreatmentKind.WallResolved, MeshKind.Structured, FieldIsStationary: true);
        var spaldingOpts = new MeshGateOptions(WallTreatmentKind.SpaldingAllYPlus, MeshKind.Structured, FieldIsStationary: true);

        // Probe #1 t245_a10 (74c28e9a): p95 = 0.908, max = 2.400 -> FAILS WallResolved on YPlusMax, PASSES SpaldingAllYPlus!
        var t245Metrics = GoodMetrics() with
        {
            MinStructuredDeterminant = 0.25,
            MeanStructuredDeterminant = 0.65,
            YPlusP95 = 0.908,
            YPlusMax = 2.400,
            YPlusP95Basis = "area-weighted"
        };
        var wrGate = MeshGateEvaluator.EvaluateMeshGate(t245Metrics, wallResolvedOpts);
        Equal(false, wrGate.Passed, "t245_a10 fails WallResolved");
        Equal("wall-resolved", wrGate.Branch);
        Equal(1, wrGate.Failures.Count);
        Equal("YPlusMax", wrGate.Failures[0].Measure);

        var spGate = MeshGateEvaluator.EvaluateMeshGate(t245Metrics, spaldingOpts);
        Equal(true, spGate.Passed, "t245_a10 passes SpaldingAllYPlus");
        Equal("spalding-all-yplus", spGate.Branch);
        Equal(false, spGate.IsScreenOnly);
        Equal(MeshGateEvaluator.CurrentEvaluatorVersion, spGate.EvaluatorVersion);
        Equal(0, spGate.Failures.Count);

        // Exact upper boundaries (2.0, 3.5) pass; (2.001, 3.5) and (2.0, 3.501) and missing values fail closed.
        Equal(true, MeshGateEvaluator.EvaluateMeshGate(t245Metrics with { YPlusP95 = 2.0, YPlusMax = 3.5 }, spaldingOpts).Passed);
        var p95Over = MeshGateEvaluator.EvaluateMeshGate(t245Metrics with { YPlusP95 = 2.001, YPlusMax = 3.5 }, spaldingOpts);
        Equal(false, p95Over.Passed);
        Equal("YPlusP95", p95Over.Failures.Single().Measure);
        var maxOver = MeshGateEvaluator.EvaluateMeshGate(t245Metrics with { YPlusP95 = 2.0, YPlusMax = 3.501 }, spaldingOpts);
        Equal(false, maxOver.Passed);
        Equal("YPlusMax", maxOver.Failures.Single().Measure);
        Equal(false, MeshGateEvaluator.EvaluateMeshGate(t245Metrics with { YPlusP95 = null }, spaldingOpts).Passed);
        Equal(false, MeshGateEvaluator.EvaluateMeshGate(t245Metrics with { YPlusMax = null }, spaldingOpts).Passed);

        // Pre-stationary is screen-only, and geometric rules 1-5 remain 100% enforced on SpaldingAllYPlus.
        var screenGate = MeshGateEvaluator.EvaluateMeshGate(t245Metrics with { YPlusP95 = null, YPlusMax = null }, spaldingOpts with { FieldIsStationary = false });
        Equal(true, screenGate.Passed);
        Equal(true, screenGate.IsScreenOnly);
        Equal("spalding-all-yplus", screenGate.Branch);

        var nonOrthoFail = MeshGateEvaluator.EvaluateMeshGate(t245Metrics with { MaxNonOrthogonalityDeg = 70.1 }, spaldingOpts);
        Equal(false, nonOrthoFail.Passed);
        Equal("MaxNonOrthogonalityDeg", nonOrthoFail.Failures.Single().Measure);
    }

    internal static MeshMetrics GoodMetrics() => new(
        MinCellVolume: 1.2e-11,
        InvalidFaces: 0,
        ZeroAreaFaces: 0,
        OpenCells: 0,
        FailedCheckMeshCount: 0,
        MaxNonOrthogonalityDeg: 42.3,
        MaxInternalSkewness: 1.8,
        MaxBoundarySkewness: 3.4,
        MinCellDeterminantLayer: 0.042,
        MinCellDeterminantCore: 0.68,
        MinStructuredDeterminant: null,
        MeanStructuredDeterminant: null,
        UpstreamChords: 12.0,
        DownstreamChords: 24.0,
        LayerExpansionRatio: 1.18,
        LayerCoverage20PlusFraction: 0.985,
        LayerCoverage10PlusFraction: 1.0,
        RegionCoverage:
        [
            new RegionLayerCoverage("leading-edge", 20, 0.99, 1.0, 1200),
            new RegionLayerCoverage("trailing-edge", 16, 0.95, 1.0, 1100),
            new RegionLayerCoverage("tip", 15, 0.96, 1.0, 600),
            new RegionLayerCoverage("root", 20, 0.99, 1.0, 500)
        ],
        YPlusMin: 0.12,
        YPlusP95: 0.62,
        YPlusMax: 1.38,
        WallFunctionLayerPoints: null,
        MinFaceWeight: 0.2,
        DeterminantSplitComputed: true,
        Geometry: new WingGeometryDeviation(0.1109, 0.1110, -0.0009, 0.0001));
}
