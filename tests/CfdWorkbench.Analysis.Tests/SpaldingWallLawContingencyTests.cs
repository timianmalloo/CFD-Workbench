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
    // recorded on untouched WallResolved emitter (Commit 1, Revision = 3).
    private const string R1MeshHashPin = "4ee3ada29933528f7ce8d93a3157c611c29d7608afc37b208ec5b902ef820345";
    private const string R1WallResolvedCaseModelHashPin = "1ad770bd620232e6ddd3ba3ff9e84cbd9cca31958b4fa835939f1c604766c1d1";
    private const string R1WallResolvedRunKeyPin = "e8dd3eb1cc63444b4677b3d5fa47df65103e414ef6522ddcb9aab92016907d04";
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
