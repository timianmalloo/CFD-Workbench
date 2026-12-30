using System.Diagnostics;
using System.Text;
using CfdWorkbench.Analysis.CfdRun;
using CfdWorkbench.Core;
using CfdWorkbench.Core.CfdRun;
using static CfdWorkbench.Analysis.Tests.AnalysisChecks;

namespace CfdWorkbench.Analysis.Tests;

/// <summary>
/// Ruling 358/361 §5(b) &amp; Ruling 362 §1 isolated contingency tests (docs/design/spalding-wall-law-fallback.md):
/// (i) default <see cref="WallTreatmentKind.WallResolved"/> emitted dictionaries, <see cref="OpenFoamCaseEmitter.Revision"/> (3),
/// case model hashes, run keys, and mesh hashes remain 100% bit-identical;
/// (ii) opt-in <see cref="WallTreatmentKind.SpaldingAllYPlus"/> emits exact <c>nutUSpaldingWallFunction</c> entries on <c>wing</c>
/// and <c>tipCap</c> (3D) / <c>wing</c> (2D) under <c>SpalartAllmaras</c>, bumps <see cref="OpenFoamCaseEmitter.EffectiveRevision"/>
/// to 4 (disjoint case hash &amp; run key, identical mesh hash), fails closed on unsupported turbulence/SU2 combinations, and
/// passes both in-process token lint and real <c>cases/tools/foam-dict-lint.py</c>.
/// </summary>
internal static class SpaldingWallLawContingencyTests
{
    private const double Salt = OperatingPoints.SaltSalinityGPerKg;
    private const string FixedAcceptedId = "00000000-0000-4000-8000-000000000084";

    // Pinned pre-change baseline digests on R1 (example.foil, 25 kn = 12.861111 m/s, 25 C salt, 3 deg, depth 0.5 m, 1.15 um)
    // recorded on untouched WallResolved emitter (Commit 1, Revision = 3). The mesh hash, case model hash and run key are renewed for mesh
    // revision 5 (FR-201): only the revision in the hash changed, and the hash recorded at mesh revision 4 stays pinned beside them.
    private const string R1MeshHashAtRevision4Pin = "4ee3ada29933528f7ce8d93a3157c611c29d7608afc37b208ec5b902ef820345";
    private const string R1MeshHashPin = "fb9808db4e72e6abcb3152756eed29230c79dca45a93670f6079dface189dd68";
    private const string R1WallResolvedCaseModelHashPin = "56c9e79c5505707c8b2e1c716bc0092f0416c09e0217bbaac40c217d918ccaa0";
    private const string R1WallResolvedRunKeyPin = "d824f4cc2112ae34e02592999364a250ba96f3288b100f869310f8e83837c82e";
    private const string R1WallResolvedEmittedFilesBlake3Pin = "a0d87c63aa11787bf733b05bfd36a93fc52b797713cc24284d6a1ea3c3eb1627";

    private const string Expected3dSpaldingNut =
        "FoamFile\n{\n    version     2.0;\n    format      ascii;\n    class       volScalarField;\n    object      nut;\n}\n\n" +
        "dimensions      [0 2 -1 0 0 0 0];\n" +
        "internalField   uniform 0;\n\n" +
        "boundaryField\n{\n" +
        "    farfield\n    {\n        type            calculated;\n        value           uniform 0;\n    }\n" +
        "    wing\n    {\n        type            nutUSpaldingWallFunction;\n        maxIter         100;\n        tolerance       1e-07;\n        value           uniform 0;\n    }\n" +
        "    tipCap\n    {\n        type            nutUSpaldingWallFunction;\n        maxIter         100;\n        tolerance       1e-07;\n        value           uniform 0;\n    }\n" +
        "    symmetry\n    {\n        type            symmetryPlane;\n    }\n" +
        "}\n";

    private const string ExpectedWallResolvedNut =
        "FoamFile\n{\n    version     2.0;\n    format      ascii;\n    class       volScalarField;\n    object      nut;\n}\n\n" +
        "dimensions      [0 2 -1 0 0 0 0];\n" +
        "internalField   uniform 0;\n\n" +
        "boundaryField\n{\n" +
        "    farfield\n    {\n        type            calculated;\n        value           uniform 0;\n    }\n" +
        "    wing\n    {\n        type            calculated;\n        value           uniform 0;\n    }\n" +
        "    symmetry\n    {\n        type            symmetryPlane;\n    }\n" +
        "}\n";

    internal static void Run()
    {
        Check("SpaldingContingency_DefaultWallResolved_OutputAndHashesBitIdentical", DefaultWallResolved_BitIdentical);
        Check("SpaldingContingency_OptInSpaldingAllYPlus_EmitsNutAndPassesCaseLint", OptInSpaldingAllYPlus_EmitsAndLints);
        Check("SpaldingContingency_ActivationRouting_ResumeGate_And_R1ToR4RunKeyInvariance", ActivationRouting_And_ResumeGate);
    }

    private static TypedCaseModel BuildR1Model()
    {
        byte[] foil = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "fixtures", "foils", "example.foil"));
        using var session = new AuthoringSession();
        session.Open(foil, FixedAcceptedId, true);
        return CfdCaseModels.WingRun(session, OperatingPoints.Custom(12.861111, 3.0, 0.5), WaterTable.At(25.0, Salt));
    }

    private static string DigestFiles(IReadOnlyDictionary<string, string> files)
    {
        var sb = new StringBuilder();
        foreach (var (k, v) in files.OrderBy(kv => kv.Key, StringComparer.Ordinal))
            sb.Append(k).Append('\0').Append(v).Append('\0');
        return Identity.Blake3(Encoding.UTF8.GetBytes(sb.ToString()));
    }

    private static void DefaultWallResolved_BitIdentical()
    {
        Equal(3, OpenFoamCaseEmitter.Revision, "OpenFoamCaseEmitter.Revision must remain 3");
        Equal(3, OpenFoamCaseEmitter.EffectiveRevision(WallTreatmentKind.WallResolved), "WallResolved effective revision");

        var r1 = BuildR1Model();
        Equal(WallTreatmentKind.WallResolved, r1.WallTreatment, "default WallTreatment must be WallResolved");
        Equal(StructuredWingMesh.ThinnerFirstLayerHeightMeters, r1.EffectiveMesh.FirstLayerHeightMeters, "R1 first cell is 1.15 um");

        var files = OpenFoamCaseEmitter.EmitCaseFiles(r1);
        OpenFoamCaseEmitter.ValidateNoUnsafeTokens(files);

        Equal(ExpectedWallResolvedNut, files["0/nut"], "WallResolved 0/nut must remain bit-identical");
        Equal(false, files["0/nut"].Contains("nutUSpaldingWallFunction", StringComparison.Ordinal), "no Spalding token in WallResolved");
        Equal(false, files["0/nut"].Contains("tipCap", StringComparison.Ordinal), "no tipCap token in WallResolved");

        string meshHash = r1.ComputeMeshHash();
        string caseModelHash = r1.ComputeCaseModelHash();
        string runKey = r1.ComputeCaseKey();
        string filesDigest = DigestFiles(files);
        Console.WriteLine($"R1-BASELINE mesh={meshHash} caseModel={caseModelHash} runKey={runKey} files={filesDigest}");

        Equal(R1MeshHashAtRevision4Pin, r1.MeshHashAt(4), "R1 meshHash at mesh revision 4 moved");
        Equal(R1MeshHashPin, meshHash, "R1 meshHash moved");
        Equal(R1WallResolvedCaseModelHashPin, caseModelHash, "R1 WallResolved caseModelHash moved");
        Equal(R1WallResolvedRunKeyPin, runKey, "R1 WallResolved runKey moved");
        Equal(R1WallResolvedEmittedFilesBlake3Pin, filesDigest, "R1 WallResolved emitted dictionary bytes moved");
    }

    private static void OptInSpaldingAllYPlus_EmitsAndLints()
    {
        Equal(4, OpenFoamCaseEmitter.SpaldingRevision, "SpaldingRevision must be 4");
        Equal(4, OpenFoamCaseEmitter.EffectiveRevision(WallTreatmentKind.SpaldingAllYPlus), "SpaldingAllYPlus effective revision");

        var r1WallResolved = BuildR1Model();
        var r1Spalding = r1WallResolved with { WallTreatment = WallTreatmentKind.SpaldingAllYPlus };

        // Paired R1 requirement (docs/design/spalding-wall-law-fallback.md §5.1): mesh hash is 100% bit-identical,
        // while caseModelHash and runKey are disjoint.
        Equal(r1WallResolved.ComputeMeshHash(), r1Spalding.ComputeMeshHash(), "paired R1 meshHash must be identical");
        Equal(false, string.Equals(r1WallResolved.ComputeCaseModelHash(), r1Spalding.ComputeCaseModelHash(), StringComparison.Ordinal),
            "SpaldingAllYPlus must not share caseModelHash with WallResolved");
        Equal(false, string.Equals(r1WallResolved.ComputeCaseKey(), r1Spalding.ComputeCaseKey(), StringComparison.Ordinal),
            "SpaldingAllYPlus must not share runKey with WallResolved");

        var wrFiles = OpenFoamCaseEmitter.EmitCaseFiles(r1WallResolved);
        var spFiles = OpenFoamCaseEmitter.EmitCaseFiles(r1Spalding);
        OpenFoamCaseEmitter.ValidateNoUnsafeTokens(spFiles);

        Equal(Expected3dSpaldingNut, spFiles["0/nut"], "3D SpaldingAllYPlus 0/nut exact dictionary");

        // Every non-nut emitted file (U, p, nuTilda, schemes, solution, controlDict, structuredMeshDict, manifest) must match WallResolved!
        foreach (var (path, content) in wrFiles)
        {
            if (path == "0/nut") continue;
            Equal(content, spFiles[path], $"non-nut file {path} must stay identical in SpaldingAllYPlus");
        }

        // CfMesh / Gmsh rewrite symmetryPlane -> symmetry in 0/nut while keeping wing + tipCap nutUSpaldingWallFunction.
        var gmshFiles = OpenFoamCaseEmitter.EmitCaseFiles(r1Spalding with { Mesh = r1Spalding.EffectiveMesh with { Mesher = MeshGenerator.Gmsh } });
        OpenFoamCaseEmitter.ValidateNoUnsafeTokens(gmshFiles);
        Equal(true, gmshFiles["0/nut"].Contains("type            symmetry;", StringComparison.Ordinal), "Gmsh symmetry rewrite");
        Equal(2, gmshFiles["0/nut"].Split("nutUSpaldingWallFunction;").Length - 1, "Gmsh wing + tipCap Spalding entries");

        // 2D Section case emits nutUSpaldingWallFunction on wing only (no tipCap) and empty frontAndBack.
        byte[] foil = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "fixtures", "foils", "example.foil"));
        using var session = new AuthoringSession();
        session.Open(foil, Guid.NewGuid().ToString("D"), true);
        var secSpalding = CfdCaseModels.Section(session, 0, OperatingPoints.Custom(7.0, 3.0, 0.5), WaterTable.At(15.0, Salt))
            with { WallTreatment = WallTreatmentKind.SpaldingAllYPlus };
        var secFiles = OpenFoamCaseEmitter.EmitCaseFiles(secSpalding);
        OpenFoamCaseEmitter.ValidateNoUnsafeTokens(secFiles);
        Equal(1, secFiles["0/nut"].Split("nutUSpaldingWallFunction;").Length - 1, "2D section has 1 Spalding wall patch (wing)");
        Equal(false, secFiles["0/nut"].Contains("tipCap", StringComparison.Ordinal), "2D section omits tipCap");
        Equal(true, secFiles["0/nut"].Contains("frontAndBack\n    {\n        type            empty;\n    }", StringComparison.Ordinal));

        // Fail-closed refusals on unsupported pairings (KOmegaSst, SU2, WallFunction).
        AssertRefuses("CFD-UNSUPPORTED-BC", () => OpenFoamCaseEmitter.EmitCaseFiles(r1Spalding with { TurbulenceModel = TurbulenceModelKind.KOmegaSst }));
        AssertRefuses("CFD-UNSUPPORTED-BC", () => Su2CaseEmitter.EmitConfigFiles(r1Spalding));
        AssertRefuses("CFD-UNSUPPORTED-BC", () => OpenFoamCaseEmitter.EmitCaseFiles(r1Spalding with { WallTreatment = WallTreatmentKind.WallFunction }));

        // Stage full SpaldingAllYPlus case and run the REAL cases/tools/foam-dict-lint.py oracle -> MUST exit 0!
        string lintScript = Path.Combine(StripFixtureTests.RepoRoot(), "cases", "tools", "foam-dict-lint.py");
        Equal(true, File.Exists(lintScript), "cases/tools/foam-dict-lint.py must exist");
        string root = Path.Combine(Path.GetTempPath(), "cfdw-spalding-m4-" + Guid.NewGuid().ToString("N"));
        try
        {
            var substrate = new LocalCfdRunSubstrate(root);
            var staged = substrate.StageCaseAsync(r1Spalding, spFiles, CancellationToken.None).GetAwaiter().GetResult();
            Equal(true, staged.Succeeded, "staging SpaldingAllYPlus case");
            var (exitCode, output) = RunPython(lintScript, staged.CaseDirectory);
            Equal(0, exitCode, "foam-dict-lint.py refused SpaldingAllYPlus case: " + output);
            Equal(true, output.Contains("lint: clean", StringComparison.Ordinal), "expected lint: clean, got: " + output);
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }

    private static void ActivationRouting_And_ResumeGate()
    {
        // Ruling 372 live unlock: ActiveEnvelope is WarmWaterBase; InterimR351 angle-factor parity stays intact.
        Equal("WarmWaterBase", RunSetupRefusals.ActiveEnvelope.Name, "ActiveEnvelope is WarmWaterBase under Ruling 372");
        Equal(RunSetupRefusals.AngleLimitFactor, StructuredWingMesh.ThinLayerAngleFactor, "Core/Analysis angle-factor parity");

        byte[] foil = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "fixtures", "foils", "example.foil"));
        using var session = new AuthoringSession();
        session.Open(foil, FixedAcceptedId, true);

        // R1-R4 (25 kn, 25 C salt, 3 deg and 6 deg) keep default WallResolved (EffectiveRevision = 3) and exact R1 runKey (#92).
        foreach (double alpha in new[] { 3.0, 6.0, -6.0 })
        {
            var rModel = CfdCaseModels.WingRun(session, OperatingPoints.Custom(12.861111, alpha, 0.5), WaterTable.At(25.0, Salt));
            Equal(StructuredWingMesh.ThinnerFirstLayerHeightMeters, rModel.EffectiveMesh.FirstLayerHeightMeters, $"R1-R4 cell at {alpha} deg");
            Equal(WallTreatmentKind.WallResolved, rModel.WallTreatment, $"R1-R4 at {alpha} deg stays WallResolved");
            Equal(3, OpenFoamCaseEmitter.EffectiveRevision(rModel.WallTreatment));
            if (alpha == 3.0) Equal(R1WallResolvedRunKeyPin, rModel.ComputeCaseKey(), "R1 default runKey unchanged");
        }

        // t245_a10 (25 kn, 24.5 C fresh, +10 deg), t245_am4 (-4 deg), and e18s_a10 (25 kn, 18 C salt, +10 deg) take (1.15 um, SpaldingAllYPlus, r4).
        foreach (var (name, temp, sal, alpha, expectedH) in new (string, double, double, double, double)[]
        {
            ("t245_a10", 24.5, 0.0, 10.0, 1.15e-6),
            ("t245_am4", 24.5, 0.0, -4.0, 1.15e-6),
            ("t245_a3", 24.5, 0.0, 3.0, 1.15e-6),
            ("e18s_a10", 18.0, Salt, 10.0, 1.15e-6),
            ("a10k25", 15.0, Salt, 10.0, 1.25e-6),
            ("ee4eb867", 15.0, Salt, 6.0, 1.25e-6),
        })
        {
            double speed = name == "ee4eb867" ? 15.433333 : 12.861111;
            var m = CfdCaseModels.WingRun(session, OperatingPoints.Custom(speed, alpha, 0.5), WaterTable.At(temp, sal));
            Equal(expectedH, m.EffectiveMesh.FirstLayerHeightMeters, $"{name} first cell");
            Equal(WallTreatmentKind.SpaldingAllYPlus, m.WallTreatment, $"{name} selects SpaldingAllYPlus");
            Equal(4, OpenFoamCaseEmitter.EffectiveRevision(m.WallTreatment), $"{name} EffectiveRevision = 4");
        }

        // StudioSolvePlan accepts Spalding points inside WarmWaterBase (a10k25 and worst corner t245_a10) without STU-SOLVE-SETTING.
        foreach (string prompt in new[] { "25 kn at 10 degrees, 45 cm deep, salt water at 15 C", "25 kn at 10 degrees, 45 cm deep, fresh water at 24.5 C" })
        {
            var step = CfdWorkbench.Analysis.Studio.StudioOrchestrator.AnswerSimReq(
                CfdWorkbench.Analysis.Studio.StudioOrchestrator.StartSimReqGrill("r1", session.Snapshot().SurfaceHash).Draft,
                prompt);
            Equal(true, step.Ready && step.Document is not null, "Studio SimReq ready for " + prompt);
            Equal(MeshGateEvaluator.SpaldingYPlusP95Limit, step.Document!.Verification.YPlusP95Max, "SimReq drafts yplus_p95_max 2.0");
            var plan = CfdWorkbench.Analysis.Studio.StudioSolvePlan.From(session, step.Document);
            var planModel = plan.Model(session, plan.Points.Single());
            Equal(WallTreatmentKind.SpaldingAllYPlus, planModel.WallTreatment, "Studio plan model selects SpaldingAllYPlus");
            Equal(MeshGateEvaluator.SpaldingYPlusMaxLimit, plan.FlowRequest(planModel, Guid.NewGuid().ToString("D"), "case").YPlusLimit,
                "FlowRequest uses Spalding y+ max 3.5");
        }

        // CfdResumeGate.Rejudge admits SpaldingAllYPlus (the current EvaluatorVersion) and rejects older EvaluatorVersion = 3.
        var priorScreen = new MeshGateResult(
            Passed: true, Branch: "spalding-all-yplus", MaxNonOrthogonalityDeg: 68.3, MaxInternalSkewness: 3.67, MaxBoundarySkewness: 3.0,
            MinCellVolume: 3.4e-16, MinCellDeterminantLayer: 1e-4, MinCellDeterminantCore: 0.2,
            LayerCoverage20PlusFraction: 0.99, LayerCoverage10PlusFraction: 1.0,
            RegionCoverage: [new("wing", 100, 0.99, 1.0)], YPlusP95: null, YPlusMax: null, IsScreenOnly: true, Failures: [],
            MinFaceWeight: 0.053, Geometry: new(0.054, 0.054, 0.0, 0.0001), EvaluatorVersion: MeshGateEvaluator.CurrentEvaluatorVersion);
        var rejudgedPass = CfdResumeGate.Rejudge(priorScreen, new MeshGateOptions(WallTreatmentKind.SpaldingAllYPlus), 0.908, 2.400, "area-weighted");
        Equal(true, rejudgedPass.Passed, "Rejudge SpaldingAllYPlus passes t245_a10 y+");
        Equal(false, rejudgedPass.IsScreenOnly, "Rejudge SpaldingAllYPlus clears IsScreenOnly");
        Equal(MeshGateEvaluator.CurrentEvaluatorVersion, rejudgedPass.EvaluatorVersion);

        var rejudgedFail = CfdResumeGate.Rejudge(priorScreen, new MeshGateOptions(WallTreatmentKind.SpaldingAllYPlus), 0.908, 3.600, "area-weighted");
        Equal(false, rejudgedFail.Passed, "Rejudge SpaldingAllYPlus fails y+ max > 3.5");
        Equal("YPlusMax", rejudgedFail.Failures.Single().Measure);

        AssertRefuses(CfdResumeGate.GateVersionMismatchCode, () =>
            CfdResumeGate.Rejudge(priorScreen with { EvaluatorVersion = 3 }, new MeshGateOptions(WallTreatmentKind.SpaldingAllYPlus), 0.908, 2.400, "area-weighted"));
    }

    private static void AssertRefuses(string expectedCode, Action action)
    {
        try { action(); }
        catch (ContractError ex) { Equal(expectedCode, ex.Code); return; }
        throw new InvalidOperationException("Expected ContractError " + expectedCode);
    }

    private static (int ExitCode, string Output) RunPython(string scriptPath, string targetDir)
    {
        string exe = OperatingSystem.IsWindows() ? "python" : "python3";
        var psi = new ProcessStartInfo(exe)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        psi.ArgumentList.Add(scriptPath);
        psi.ArgumentList.Add(targetDir);
        using var proc = Process.Start(psi)!;
        string stdout = proc.StandardOutput.ReadToEnd();
        string stderr = proc.StandardError.ReadToEnd();
        proc.WaitForExit(15_000);
        return (proc.ExitCode, stdout + stderr);
    }
}
