using System.Diagnostics;
using System.Globalization;
using System.Runtime.Versioning;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using CfdWorkbench.Core;
using CfdWorkbench.Core.CfdRun;

namespace W9M4Trial;

/// <summary>
/// Red-first tests for W9 M4 Gmsh preparation (4-solid blunt surface closure &amp; orientation, Gmsh 4.12.1 keyword/option
/// allow-list refusing 2D BoundaryLayer / Netgen / ScaleLastLayer / unknown options, G1 vs G2 diff guard, dry-replay case
/// emission via the exact same writer), indent-independent OpenFOAM boundary parser and patch-type fixer, judging
/// (gmsh / gmshToFoam / checkMesh step rules, worst-places extraction from polyMesh/sets), and split-job joint verdict.
/// </summary>
internal static class GmshSelfTests
{
    public static void Run(string repoRoot)
    {
        string tempRoot = Path.Combine(Path.GetTempPath(), "w9-m4-gmsh-selftest-" + Guid.NewGuid().ToString("N")[..8]);
        try
        {
            VerifyPrepareSurfaceGeoGuardsAndDryReplay(repoRoot, Path.Combine(tempRoot, "prep"), Path.Combine(tempRoot, "dry"));
            VerifyBoundaryParserAndPatchFixer(Path.Combine(tempRoot, "bdy"));
            VerifyDryReplayRunnerGuards(repoRoot, Path.Combine(tempRoot, "runner"));
            VerifyJudgeNormalCrashAndWorstPlaces(repoRoot, Path.Combine(tempRoot, "judge"));
            VerifySplitRowJointVerdict(repoRoot, Path.Combine(tempRoot, "split"));
            Console.WriteLine("GMSH SELF-TEST PASSED: 4-solid blunt STL guard, Gmsh 4.12.1 keyword allow-list, G1/G2 diff guard, dry-replay emitter & exit-propagation guard, indent-independent boundary parser, worst-places extractor, and split-job verdict verified.");
        }
        finally
        {
            if (Directory.Exists(tempRoot)) Directory.Delete(tempRoot, recursive: true);
        }
    }

    private static void VerifyPrepareSurfaceGeoGuardsAndDryReplay(string repoRoot, string dir, string dryDir)
    {
        CasePreparer.Run(repoRoot, dir, trial: CasePreparer.GmshTrial);

        if (!Directory.Exists(Path.Combine(dir, "G1")) || !Directory.Exists(Path.Combine(dir, "G2")))
            throw new InvalidOperationException("Gmsh prepare must emit G1 and G2.");
        if (Directory.Exists(Path.Combine(dir, "C1")) || Directory.Exists(Path.Combine(dir, "S1")))
            throw new InvalidOperationException("Gmsh prepare must not emit cfMesh or snappy rows.");

        double expectedAreaM2;
        using (var doc = JsonDocument.Parse(BluntSurface.ReadAllTextShared(Path.Combine(dir, "trial-meta.json"))))
        {
            var root = doc.RootElement;
            if (root.GetProperty("trialName").GetString() != "gmsh")
                throw new InvalidOperationException("trial-meta.json missing trialName='gmsh'.");
            if (root.GetProperty("gmshPackagePin").GetString() != "gmsh=4.12.1+ds1-1.1build2")
                throw new InvalidOperationException("trial-meta.json missing pinned gmsh version.");
            expectedAreaM2 = root.GetProperty("halfWettedAreaSquareMeters").GetDouble();
        }

        string? stlSample = null;
        foreach (string id in new[] { "G1", "G2" })
        {
            string rowDir = Path.Combine(dir, id);
            string geoPath = Path.Combine(rowDir, "constant", "triSurface", "wing.geo");
            string gmshStlPath = Path.Combine(rowDir, "constant", "triSurface", "wing-gmsh.stl");
            string wingStlPath = Path.Combine(rowDir, "constant", "triSurface", "wing.stl");

            if (!File.Exists(geoPath) || !File.Exists(gmshStlPath) || !File.Exists(wingStlPath))
                throw new InvalidOperationException($"{id} missing wing.geo, wing-gmsh.stl, or wing.stl.");
            if (File.Exists(Path.Combine(rowDir, "system", "meshDict")) || File.Exists(Path.Combine(rowDir, "system", "snappyHexMeshDict")))
                throw new InvalidOperationException($"{id} must not emit meshDict or snappyHexMeshDict.");

            string stl = BluntSurface.ReadAllTextShared(gmshStlPath);
            stlSample ??= stl;
            var (tris, areaM2, solids) = GmshPreparer.VerifyGmshSurfaceClosureAndSolids(stl, expectedAreaM2);
            if (tris < 60_000 || Math.Abs(areaM2 - expectedAreaM2) / expectedAreaM2 > 1e-5 || solids["tebase"] <= 0)
                throw new InvalidOperationException($"{id} wing-gmsh.stl unexpected geometry (tris={tris}, area={areaM2}, tebase={solids["tebase"]}).");
        }

        // Negative tests on 4-solid blunt STL: missing tebase solid, dropped interior facet (off-root open edge), flipped facet.
        string missingTebase = stlSample!.Replace("solid tebase\n", "solid other\n", StringComparison.Ordinal)
                                         .Replace("endsolid tebase\n", "endsolid other\n", StringComparison.Ordinal);
        AssertThrows("missing tebase solid", () => GmshPreparer.VerifyGmshSurfaceClosureAndSolids(missingTebase, expectedAreaM2));

        int tipIdx = stlSample.IndexOf("solid tip\n", StringComparison.Ordinal);
        int fStart = stlSample.IndexOf("facet normal ", tipIdx, StringComparison.Ordinal);
        int fEnd = stlSample.IndexOf("endfacet\n", fStart, StringComparison.Ordinal) + "endfacet\n".Length;
        string crackedStl = stlSample.Remove(fStart, fEnd - fStart);
        AssertThrows("off-root open edge in wing-gmsh.stl", () => GmshPreparer.VerifyGmshSurfaceClosureAndSolids(crackedStl, expectedAreaM2));

        string flippedOne = FlipFirstFacetAt(stlSample, tipIdx);
        AssertThrows("inconsistent winding in wing-gmsh.stl", () => GmshPreparer.VerifyGmshSurfaceClosureAndSolids(flippedOne, expectedAreaM2));

        // Verify G1 vs G2 diff guard and Gmsh 4.12.1 keyword allow-list.
        var g1Text = ReadCaseTextFiles(Path.Combine(dir, "G1"));
        var g2Text = ReadCaseTextFiles(Path.Combine(dir, "G2"));
        _ = GmshPreparer.VerifyAndCollectG1G2Diff(g1Text, g2Text);

        string g1Geo = g1Text[GmshCase.GeoPath];
        string g2Geo = g2Text[GmshCase.GeoPath];

        // Red-first: forbidden 2D-only BoundaryLayer, Netgen (stripped in +ds1), ScaleLastLayer, Frontal 3D (4), unknown Mesh option, missing StopAtDistMax, unsafe SystemCall.
        AssertThrows("2D-only BoundaryLayer field", () => GmshPreparer.ValidateGmshGeoKeywords(g1Geo + "Field[9] = BoundaryLayer;\n", "badBL"));
        AssertThrows("2D-only BoundaryLayerFanElements", () => GmshPreparer.ValidateGmshGeoKeywords(g1Geo + "Mesh.BoundaryLayerFanElements = 8;\n", "badFan"));
        AssertThrows("stripped OptimizeNetgen", () => GmshPreparer.ValidateGmshGeoKeywords(g1Geo + "Mesh.OptimizeNetgen = 1;\n", "badNetgen"));
        AssertThrows("ratio-breaking ScaleLastLayer", () => GmshPreparer.ValidateGmshGeoKeywords(g1Geo.Replace("Recombine;", "Recombine; ScaleLastLayer;", StringComparison.Ordinal), "badScale"));
        AssertThrows("stripped Frontal/Netgen Algorithm3D=4", () => GmshPreparer.ValidateGmshGeoKeywords(g1Geo.Replace("Mesh.Algorithm3D = 10;", "Mesh.Algorithm3D = 4;", StringComparison.Ordinal), "badAlgo3D"));
        AssertThrows("unknown Mesh option", () => GmshPreparer.ValidateGmshGeoKeywords(g1Geo + "Mesh.BogusOption = 1;\n", "badMeshOpt"));
        AssertThrows("missing StopAtDistMax=1", () => GmshPreparer.ValidateGmshGeoKeywords(g1Geo.Replace("Field[2].StopAtDistMax = 1;", "Field[2].StopAtDistMax = 0;", StringComparison.Ordinal), "badStopAt"));
        AssertThrows("wrong MSH format 4.1", () => GmshPreparer.ValidateGmshGeoKeywords(g1Geo.Replace("Mesh.MshFileVersion = 2.2;", "Mesh.MshFileVersion = 4.1;", StringComparison.Ordinal), "badMshVer"));
        AssertThrows("SystemCall command", () => GmshPreparer.ValidateGmshGeoKeywords(g1Geo + "SystemCall \"id\";\n", "badSysCall"));

        // Red-first: G1/G2 drift on layer stack or extra changed file must be refused.
        var badLayerDrift = new SortedDictionary<string, string>(g2Text, StringComparer.Ordinal);
        badLayerDrift[GmshCase.GeoPath] = badLayerDrift[GmshCase.GeoPath].Replace("0.005,", "0.01,", StringComparison.Ordinal);
        AssertThrows("layer stack drift between G1 and G2", () => GmshPreparer.VerifyAndCollectG1G2Diff(g1Text, badLayerDrift));

        var badExtraFile = new SortedDictionary<string, string>(g2Text, StringComparer.Ordinal) { ["system/extra"] = "x\n" };
        AssertThrows("extra file diff between G1 and G2", () => GmshPreparer.VerifyAndCollectG1G2Diff(g1Text, badExtraFile));

        // Verify dry-replay case emitter uses the exact same writer and passes the exact same validators.
        CasePreparer.RunGmshDryReplay(dryDir);
        string dryGeo = BluntSurface.ReadAllTextShared(Path.Combine(dryDir, "DRY", "constant", "triSurface", "wing.geo"));
        GmshPreparer.ValidateGmshGeoKeywords(dryGeo, "DRY wing.geo");
        if (!File.Exists(Path.Combine(dryDir, "DRY", "constant", "triSurface", "wing-gmsh.stl")) ||
            !File.Exists(Path.Combine(dryDir, "DRY", "system", "fvSchemes")))
            throw new InvalidOperationException("Dry-replay case missing wing-gmsh.stl or system/fvSchemes.");
    }

    private static void VerifyBoundaryParserAndPatchFixer(string dir)
    {
        // Column-0 unindented boundary (the exact format that broke cfMesh run 1's indent regex!) plus quoted patch name.
        const string unindentedBoundary =
            "FoamFile { version 2.0; format ascii; class polyBoundaryMesh; object boundary; }\n" +
            "3\n(\n" +
            "\"wing\"\n{\n    type patch;\n    physicalType patch;\n    nFaces 882;\n    startFace 67027;\n}\n" +
            "symmetry\n{\n    type patch;\n    physicalType patch;\n    nFaces 1197;\n    startFace 67909;\n}\n" +
            "farfield { type patch; physicalType patch; nFaces 597; startFace 69106; }\n" +
            ")\n";

        string caseDir = Path.Combine(dir, "case1");
        Directory.CreateDirectory(Path.Combine(caseDir, "constant", "polyMesh"));
        File.WriteAllText(Path.Combine(caseDir, "constant", "polyMesh", "boundary"), unindentedBoundary);

        // FixAndVerifyGmshBoundary must parse column-0 / quoted / single-line entries, set wall/symmetry/patch, and save meta/boundary.txt.
        CasePreparer.FixAndVerifyGmshBoundary(caseDir);
        var verified = GmshPreparer.VerifyOpenFoamBoundaryFile(caseDir, requireTypedGmshPatches: true);
        AssertEqInt("boundary patch count", 3, verified.Count);
        AssertEq("wing type", "wall", verified.Single(p => p.Name == "wing").Type);
        AssertEq("symmetry type", "symmetry", verified.Single(p => p.Name == "symmetry").Type);
        AssertEq("farfield type", "patch", verified.Single(p => p.Name == "farfield").Type);
        if (!File.Exists(Path.Combine(caseDir, "meta", "boundary.txt")))
            throw new InvalidOperationException("FixAndVerifyGmshBoundary did not save meta/boundary.txt.");

        // CLI verify-boundary must exit 0 (green) on the right boundary and non-zero (red) on planted wrong boundaries.
        AssertEqInt("CLI verify-boundary right boundary", 0, Program.Main(["verify-boundary", caseDir]));

        // Red-first: defaultFaces extra patch, missing wing patch, untyped wing patch, zero-face patch, or wrong declared count must all be refused.
        const string withDefaultFaces =
            "4\n(\nwing { type patch; nFaces 10; startFace 0; }\nsymmetry { type patch; nFaces 10; startFace 10; }\nfarfield { type patch; nFaces 10; startFace 20; }\ndefaultFaces { type patch; nFaces 2; startFace 30; }\n)\n";
        AssertThrows("defaultFaces extra patch", () => GmshPreparer.VerifyOpenFoamBoundaryText(withDefaultFaces, false, "withDefaultFaces"));

        string badDefaultFacesDir = Path.Combine(dir, "case-bad-defaultfaces");
        Directory.CreateDirectory(Path.Combine(badDefaultFacesDir, "constant", "polyMesh"));
        File.WriteAllText(Path.Combine(badDefaultFacesDir, "constant", "polyMesh", "boundary"), withDefaultFaces);
        if (Program.Main(["verify-boundary", badDefaultFacesDir]) == 0)
            throw new InvalidOperationException("CLI verify-boundary must exit non-zero on defaultFaces boundary.");

        const string untypedWing =
            "3\n(\nwing { type patch; nFaces 10; startFace 0; }\nsymmetry { type symmetry; nFaces 10; startFace 10; }\nfarfield { type patch; nFaces 10; startFace 20; }\n)\n";
        string badUntypedDir = Path.Combine(dir, "case-bad-untyped");
        Directory.CreateDirectory(Path.Combine(badUntypedDir, "constant", "polyMesh"));
        File.WriteAllText(Path.Combine(badUntypedDir, "constant", "polyMesh", "boundary"), untypedWing);
        if (Program.Main(["verify-boundary", badUntypedDir]) == 0)
            throw new InvalidOperationException("CLI verify-boundary must exit non-zero when wing is not typed wall.");

        const string zeroWingFaces =
            "3\n(\nwing { type wall; nFaces 0; startFace 0; }\nsymmetry { type symmetry; nFaces 10; startFace 0; }\nfarfield { type patch; nFaces 10; startFace 10; }\n)\n";
        AssertThrows("zero-face wing patch", () => GmshPreparer.VerifyOpenFoamBoundaryText(zeroWingFaces, true, "zeroWingFaces"));

        const string wrongCount =
            "2\n(\nwing { type wall; nFaces 5; startFace 0; }\nsymmetry { type symmetry; nFaces 5; startFace 5; }\nfarfield { type patch; nFaces 5; startFace 10; }\n)\n";
        AssertThrows("mismatched declared patch count", () => GmshPreparer.VerifyOpenFoamBoundaryText(wrongCount, true, "wrongCount"));
    }

    private static void VerifyDryReplayRunnerGuards(string repoRoot, string dir)
    {
        string runnerPath = Path.Combine(repoRoot, "docs", "proof", "w9-m4-trial", "run-gmsh.sh");
        string workflowPath = Path.Combine(repoRoot, ".github", "workflows", "m4-gmsh-trial.yml");
        string runnerText = BluntSurface.ReadAllTextShared(runnerPath);
        string workflowText = BluntSurface.ReadAllTextShared(workflowPath);

        if (!runnerText.Contains("verify-boundary", StringComparison.Ordinal) || !runnerText.Contains("vb_rc=$?", StringComparison.Ordinal))
            throw new InvalidOperationException("run-gmsh.sh must carry verify-boundary exit status explicitly (vb_rc=$?).");
        if (!runnerText.Contains("-info 2>&1", StringComparison.Ordinal) || !runnerText.Contains("EXPECTED_GMSH_VERSION=\"4.12.1\"", StringComparison.Ordinal))
            throw new InvalidOperationException("run-gmsh.sh must capture gmsh -info from both streams and compare pinned 4.12.1.");
        if (!workflowText.Contains("/usr/bin/gmsh -info > \"$GMSH_INFO_LOG\" 2>&1", StringComparison.Ordinal) ||
            !workflowText.Contains("EXPECTED_GMSH_VER=\"4.12.1\"", StringComparison.Ordinal))
            throw new InvalidOperationException("m4-gmsh-trial.yml must capture gmsh -info from both streams and compare pinned 4.12.1.");

        if (!OperatingSystem.IsLinux())
            return;

        // End-to-end Linux proof of run-gmsh.sh --dry-replay with stub gmsh/gmshToFoam/checkMesh and real prepare binary:
        // (1) right boundary + stderr gmsh -info 4.12.1/Hxt -> GREEN (exit 0);
        // (2) planted wrong boundary before verify-boundary -> RED (non-zero);
        // (3) planted wrong boundary from gmshToFoam -> RED (non-zero);
        // (4) wrong gmsh version on stderr (4.11.0) -> RED with explicit STOP message.
        Directory.CreateDirectory(dir);
        string prepBin = ResolveLinuxPrepareInvoker(dir);

        var ok = RunStubDryReplay(runnerPath, prepBin, Path.Combine(dir, "ok"),
            gmshInfoStderr: "Version       : 4.12.1\nBuild options : 64Bit Hxt Mesh\n",
            plantBadAtGtf: false, plantBadBeforeVerify: false);
        if (ok.ExitCode != 0 || !ok.Stdout.Contains("DRY REPLAY PASSED", StringComparison.Ordinal))
            throw new InvalidOperationException($"Expected green dry replay on right boundary, got exit={ok.ExitCode}\nSTDOUT:\n{ok.Stdout}\nSTDERR:\n{ok.Stderr}");

        var badVerify = RunStubDryReplay(runnerPath, prepBin, Path.Combine(dir, "bad-verify"),
            gmshInfoStderr: "Version       : 4.12.1\nBuild options : 64Bit Hxt Mesh\n",
            plantBadAtGtf: false, plantBadBeforeVerify: true);
        if (badVerify.ExitCode == 0 || !badVerify.Stderr.Contains("DRY REPLAY FAILED", StringComparison.Ordinal))
            throw new InvalidOperationException($"Expected red dry replay on planted wrong boundary at verify-boundary, got exit={badVerify.ExitCode}\nSTDOUT:\n{badVerify.Stdout}\nSTDERR:\n{badVerify.Stderr}");

        var badGtf = RunStubDryReplay(runnerPath, prepBin, Path.Combine(dir, "bad-gtf"),
            gmshInfoStderr: "Version       : 4.12.1\nBuild options : 64Bit Hxt Mesh\n",
            plantBadAtGtf: true, plantBadBeforeVerify: false);
        if (badGtf.ExitCode == 0 || !badGtf.Stderr.Contains("DRY REPLAY FAILED", StringComparison.Ordinal))
            throw new InvalidOperationException($"Expected red dry replay on planted wrong boundary at gmshToFoam, got exit={badGtf.ExitCode}\nSTDOUT:\n{badGtf.Stdout}\nSTDERR:\n{badGtf.Stderr}");

        var badVer = RunStubDryReplay(runnerPath, prepBin, Path.Combine(dir, "bad-ver"),
            gmshInfoStderr: "Version       : 4.11.0\nBuild options : 64Bit Hxt Mesh\n",
            plantBadAtGtf: false, plantBadBeforeVerify: false);
        if (badVer.ExitCode == 0 || !badVer.Stderr.Contains("STOP", StringComparison.Ordinal) ||
            !badVer.Stderr.Contains("4.11.0", StringComparison.Ordinal) || !badVer.Stderr.Contains("4.12.1", StringComparison.Ordinal))
            throw new InvalidOperationException($"Expected red stop-in-words on wrong gmsh -info version from stderr, got exit={badVer.ExitCode}\nSTDOUT:\n{badVer.Stdout}\nSTDERR:\n{badVer.Stderr}");
    }

    [SupportedOSPlatform("linux")]
    private static string ResolveLinuxPrepareInvoker(string dir)
    {
        string? proc = Environment.ProcessPath;
        if (!string.IsNullOrEmpty(proc) && !string.Equals(Path.GetFileNameWithoutExtension(proc), "dotnet", StringComparison.OrdinalIgnoreCase))
            return proc;

        string shim = Path.Combine(dir, "prepare-shim.sh");
        string dll = typeof(Program).Assembly.Location;
        File.WriteAllText(shim, $"#!/usr/bin/env bash\nexec \"{proc ?? "dotnet"}\" \"{dll}\" \"$@\"\n", new UTF8Encoding(false));
        File.SetUnixFileMode(shim, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        return shim;
    }

    [SupportedOSPlatform("linux")]
    private static (int ExitCode, string Stdout, string Stderr) RunStubDryReplay(
        string runnerPath, string prepBin, string workDir, string gmshInfoStderr, bool plantBadAtGtf, bool plantBadBeforeVerify)
    {
        string stubBin = Path.Combine(workDir, "stubs");
        string dryDir = Path.Combine(workDir, "dry");
        Directory.CreateDirectory(stubBin);
        CasePreparer.RunGmshDryReplay(dryDir);

        string infoFile = Path.Combine(workDir, "gmsh-info.txt");
        File.WriteAllText(infoFile, gmshInfoStderr, new UTF8Encoding(false));

        string gmshStub = Path.Combine(stubBin, "gmsh");
        File.WriteAllText(gmshStub,
            "#!/usr/bin/env bash\n" +
            "if [ \"${1:-}\" = \"-info\" ]; then\n" +
            $"  cat \"{infoFile}\" >&2\n" +
            "  exit 0\n" +
            "fi\n" +
            "out=\"\"\n" +
            "while [ $# -gt 0 ]; do\n" +
            "  if [ \"$1\" = \"-o\" ]; then out=\"$2\"; shift 2; else shift; fi\n" +
            "done\n" +
            "mkdir -p \"$(dirname \"$out\")\"\n" +
            "printf '$MeshFormat\\n2.2 0 8\\n$EndMeshFormat\\n' > \"$out\"\n" +
            "echo 'Info : Done meshing 3D'\n" +
            "exit 0\n",
            new UTF8Encoding(false));

        string goodBoundary =
            "FoamFile { version 2.0; format ascii; class polyBoundaryMesh; object boundary; }\\n" +
            "3\\n(\\n" +
            "wing\\n{\\n    type patch;\\n    physicalType patch;\\n    nFaces 10;\\n    startFace 0;\\n}\\n" +
            "symmetry\\n{\\n    type patch;\\n    physicalType patch;\\n    nFaces 10;\\n    startFace 10;\\n}\\n" +
            "farfield\\n{\\n    type patch;\\n    physicalType patch;\\n    nFaces 10;\\n    startFace 20;\\n}\\n" +
            ")\\n";
        string badBoundary =
            "FoamFile { version 2.0; format ascii; class polyBoundaryMesh; object boundary; }\\n" +
            "4\\n(\\n" +
            "wing { type wall; nFaces 10; startFace 0; }\\n" +
            "symmetry { type symmetry; nFaces 10; startFace 10; }\\n" +
            "farfield { type patch; nFaces 10; startFace 20; }\\n" +
            "defaultFaces { type patch; nFaces 2; startFace 30; }\\n" +
            ")\\n";

        string gtfStub = Path.Combine(stubBin, "gmshToFoam");
        File.WriteAllText(gtfStub,
            "#!/usr/bin/env bash\n" +
            "case_dir=\"$2\"\n" +
            "mkdir -p \"$case_dir/constant/polyMesh\"\n" +
            "for f in points faces owner neighbour; do printf 'stub\\n' > \"$case_dir/constant/polyMesh/$f\"; done\n" +
            $"printf '{(plantBadAtGtf ? badBoundary : goodBoundary)}' > \"$case_dir/constant/polyMesh/boundary\"\n" +
            "exit 0\n",
            new UTF8Encoding(false));

        string checkStub = Path.Combine(stubBin, "checkMesh");
        string plantCorrupt = plantBadBeforeVerify
            ? $"printf '{badBoundary}' > \"$case_dir/constant/polyMesh/boundary\"\n"
            : "";
        File.WriteAllText(checkStub,
            "#!/usr/bin/env bash\n" +
            "case_dir=\"\"\n" +
            "while [ $# -gt 0 ]; do\n" +
            "  if [ \"$1\" = \"-case\" ]; then case_dir=\"$2\"; shift 2; else shift; fi\n" +
            "done\n" +
            "mkdir -p \"$case_dir/0\"\n" +
            "printf '0.95\\n' > \"$case_dir/0/cellDeterminant\"\n" +
            plantCorrupt +
            "echo 'Mesh OK.'\n" +
            "exit 0\n",
            new UTF8Encoding(false));

        foreach (string s in new[] { gmshStub, gtfStub, checkStub })
            File.SetUnixFileMode(s, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);

        var psi = new ProcessStartInfo("bash")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false
        };
        psi.ArgumentList.Add(runnerPath);
        psi.ArgumentList.Add("--dry-replay");
        psi.ArgumentList.Add(dryDir);
        psi.ArgumentList.Add(prepBin);
        psi.Environment["M4_GMSH_BIN"] = gmshStub;
        psi.Environment["M4_OF_MODE"] = "direct";
        psi.Environment["PATH"] = stubBin + ":" + (Environment.GetEnvironmentVariable("PATH") ?? "/usr/bin:/bin");

        using var proc = Process.Start(psi) ?? throw new InvalidOperationException("Failed to start bash for dry-replay self-test.");
        string stdout = proc.StandardOutput.ReadToEnd();
        string stderr = proc.StandardError.ReadToEnd();
        proc.WaitForExit();
        return (proc.ExitCode, stdout, stderr);
    }

    private static void VerifyJudgeNormalCrashAndWorstPlaces(string repoRoot, string dir)
    {
        CasePreparer.Run(repoRoot, dir, trial: CasePreparer.GmshTrial);

        // G1: valid gmsh + gmshToFoam + checkMesh + polyMesh/sets/wrongOrientedFaces -> failed + worst-places written.
        PlantGmshRow(Path.Combine(dir, "G1"), gmshExit: 0, gmshLog: "Info : Done meshing 3D\n", plantDefectSet: true);

        // G2: gmsh exited 1 (e.g. PLC error even if partial .msh written) -> crashed, never gated.
        PlantGmshRow(Path.Combine(dir, "G2"), gmshExit: 1, gmshLog: "Error : HXT 3D mesh failed\n", plantDefectSet: false);

        var (trialWord, rows) = TrialJudge.Judge(repoRoot, dir); // auto-detects gmsh
        AssertEqInt("Gmsh.rowCount", 2, rows.Count);
        AssertEq("Gmsh.G1.Word", "failed", rows[0].Word);
        AssertEq("Gmsh.G2.Word", "crashed", rows[1].Word);
        AssertEq("Gmsh.trialWord", "failed", trialWord);

        string worstJsonPath = Path.Combine(dir, "G1", "meta", "worst-places.json");
        string worstTxtPath = Path.Combine(dir, "G1", "meta", "worst-places.txt");
        string bdyCopyPath = Path.Combine(dir, "G1", "meta", "boundary.txt");
        if (!File.Exists(worstJsonPath) || !File.Exists(worstTxtPath) || !File.Exists(bdyCopyPath))
            throw new InvalidOperationException("Judge must write meta/worst-places.json, meta/worst-places.txt, and meta/boundary.txt.");
        string worstTxt = BluntSurface.ReadAllTextShared(worstTxtPath);
        if (!worstTxt.Contains("wrongOrientedFaces: 1 faces", StringComparison.Ordinal))
            throw new InvalidOperationException($"Expected wrongOrientedFaces count 1 in worst-places.txt, got:\n{worstTxt}");
    }

    private static void VerifySplitRowJointVerdict(string repoRoot, string dir)
    {
        string jobG1 = Path.Combine(dir, "job-g1");
        string jobG2 = Path.Combine(dir, "job-g2");
        string joint = Path.Combine(dir, "joint");
        Directory.CreateDirectory(joint);

        CasePreparer.Run(repoRoot, jobG1, trial: CasePreparer.GmshTrial);
        CasePreparer.Run(repoRoot, jobG2, trial: CasePreparer.GmshTrial);

        PlantGmshRow(Path.Combine(jobG1, "G1"), gmshExit: 0, gmshLog: "Info : Done meshing 3D\n", plantDefectSet: true);
        PlantGmshRow(Path.Combine(jobG2, "G2"), gmshExit: 1, gmshLog: "Error : HXT 3D mesh failed\n", plantDefectSet: false);

        var (w1, r1) = TrialJudge.Judge(repoRoot, jobG1, trial: CasePreparer.GmshTrial, rowFilter: "G1");
        var (w2, r2) = TrialJudge.Judge(repoRoot, jobG2, trial: CasePreparer.GmshTrial, rowFilter: "G2");
        AssertEq("Split.G1.Word", "failed", r1[0].Word);
        AssertEq("Split.G2.Word", "crashed", r2[0].Word);
        AssertEq("Split.G1.Trial", "failed", w1);
        AssertEq("Split.G2.Trial", "incomplete", w2);

        string prepHashes =
            CasePreparer.Sha256Hex(BluntSurface.ReadAllBytesShared(Path.Combine(jobG1, "trial-meta.json"))) + "  trial-meta.json\n" +
            CasePreparer.Sha256Hex(BluntSurface.ReadAllBytesShared(Path.Combine(jobG1, "G1", "hashes.sha256"))) + "  G1/hashes.sha256\n" +
            CasePreparer.Sha256Hex(BluntSurface.ReadAllBytesShared(Path.Combine(jobG1, "G2", "hashes.sha256"))) + "  G2/hashes.sha256\n";
        const string sha = "fedcba9876543210fedcba9876543210fedcba98";

        Directory.CreateDirectory(Path.Combine(joint, "G1"));
        Directory.CreateDirectory(Path.Combine(joint, "G2"));
        File.WriteAllText(Path.Combine(joint, "commit.txt"), sha + "\n");
        File.WriteAllText(Path.Combine(joint, "preparer-hashes.sha256"), prepHashes);
        foreach (var (id, src) in new[] { ("G1", jobG1), ("G2", jobG2) })
        {
            File.Copy(Path.Combine(src, id, "row-eval.json"), Path.Combine(joint, id, "row-eval.json"), overwrite: true);
            File.WriteAllText(Path.Combine(joint, id, "commit.txt"), sha + "\n");
            File.WriteAllText(Path.Combine(joint, id, "preparer-hashes.sha256"), prepHashes);
        }

        var (jointWord, jointNote, jointRows) = TrialJudge.CombineRowVerdicts(joint, CasePreparer.GmshTrial);
        AssertEq("Joint.Gmsh.trialWord", "failed", jointWord);
        AssertEqInt("Joint.Gmsh.count", 2, jointRows.Count);
        if (string.IsNullOrWhiteSpace(jointNote) || !jointNote.Contains("G2 (crashed)", StringComparison.Ordinal))
            throw new InvalidOperationException($"Joint Gmsh verdict note must name G2 (crashed), got '{jointNote}'.");
    }

    private static void PlantGmshRow(string caseDir, int gmshExit, string gmshLog, bool plantDefectSet)
    {
        string meta = Path.Combine(caseDir, "meta");
        string poly = Path.Combine(caseDir, "constant", "polyMesh");
        Directory.CreateDirectory(meta);
        Directory.CreateDirectory(poly);

        File.WriteAllText(Path.Combine(meta, "processor.txt"), "Synthetic Test CPU\n");
        File.WriteAllText(Path.Combine(meta, "uname-m.txt"), "x86_64\n");
        File.WriteAllText(Path.Combine(meta, "exit.gmsh"), gmshExit.ToString(CultureInfo.InvariantCulture) + "\n");
        File.WriteAllText(Path.Combine(meta, "exit.gmshToFoam"), "0\n");
        File.WriteAllText(Path.Combine(meta, "exit.fixPatches"), "0\n");
        File.WriteAllText(Path.Combine(meta, "exit.checkMesh"), "0\n");
        File.WriteAllText(Path.Combine(meta, "cap.gmsh"), "none\n");
        File.WriteAllText(Path.Combine(meta, "cap.gmshToFoam"), "none\n");
        File.WriteAllText(Path.Combine(meta, "cap.fixPatches"), "none\n");
        File.WriteAllText(Path.Combine(meta, "cap.checkMesh"), "none\n");
        File.WriteAllText(Path.Combine(meta, "wall_s.gmsh"), "10.0\n");
        File.WriteAllText(Path.Combine(meta, "wall_s.gmshToFoam"), "2.0\n");
        File.WriteAllText(Path.Combine(meta, "wall_s.checkMesh"), "1.0\n");
        File.WriteAllText(Path.Combine(meta, "time.gmsh"), "\tMaximum resident set size (kbytes): 153600\n");
        File.WriteAllText(Path.Combine(meta, "mesh_written.txt"), gmshExit == 0 ? "1\n" : "0\n");
        File.WriteAllText(Path.Combine(caseDir, "log.gmsh"), gmshLog);

        if (gmshExit != 0) return;

        File.WriteAllText(Path.Combine(poly, "points"),
            "FoamFile { version 2.0; format ascii; class vectorField; object points; }\n" +
            "8\n(\n(0 0 0)\n(0.1 0 0)\n(0.1 0.1 0)\n(0 0.1 0)\n(0 0 0.1)\n(0.1 0 0.1)\n(0.1 0.1 0.1)\n(0 0.1 0.1)\n)\n");
        File.WriteAllText(Path.Combine(poly, "faces"),
            "FoamFile { version 2.0; format ascii; class faceList; object faces; }\n" +
            "6\n(\n4(0 4 7 3)\n4(1 2 6 5)\n4(0 1 5 4)\n4(3 7 6 2)\n4(0 3 2 1)\n4(4 5 6 7)\n)\n");
        File.WriteAllText(Path.Combine(poly, "owner"),
            "FoamFile { version 2.0; format ascii; class labelList; object owner; }\n6\n(\n0\n0\n0\n0\n0\n0\n)\n");
        File.WriteAllText(Path.Combine(poly, "neighbour"),
            "FoamFile { version 2.0; format ascii; class labelList; object neighbour; }\n0\n(\n)\n");
        File.WriteAllText(Path.Combine(poly, "boundary"),
            "FoamFile { version 2.0; format ascii; class polyBoundaryMesh; object boundary; }\n" +
            "3\n(\n    farfield\n    {\n        type patch;\n        nFaces 4;\n        startFace 0;\n    }\n" +
            "    symmetry\n    {\n        type symmetry;\n        nFaces 1;\n        startFace 4;\n    }\n" +
            "    wing\n    {\n        type wall;\n        nFaces 1;\n        startFace 5;\n    }\n)\n");

        if (plantDefectSet)
        {
            Directory.CreateDirectory(Path.Combine(poly, "sets"));
            File.WriteAllText(Path.Combine(poly, "sets", "wrongOrientedFaces"),
                "FoamFile { version 2.0; format ascii; class faceSet; object wrongOrientedFaces; }\n1\n(\n5\n)\n");
        }

        Directory.CreateDirectory(Path.Combine(caseDir, "0"));
        File.WriteAllText(Path.Combine(caseDir, "0", "cellDeterminant"),
            "FoamFile { version 2.0; format ascii; class volScalarField; object cellDeterminant; }\n" +
            "internalField   nonuniform List<scalar>\n1\n(\n0.95\n);\n");

        File.WriteAllText(Path.Combine(caseDir, "log.checkMesh"),
            "    cells:            1\n" +
            "    Overall domain bounding box (-1.44 0 -1.45) (3.00 3.15 1.45)\n" +
            "    Min volume = 0.001. Max volume = 0.001.\n" +
            "    Mesh non-orthogonality Max: 78.5 average: 12.0\n" +
            "    Max skewness = 2.5 OK.\n" +
            "    Face interpolation weight : minimum: 0.45\n" +
            "    Cell determinant (wellposedness) : minimum: 0.95\n" +
            "    wing                 1        4      ok (non-closed singly connected)  (0 0 0.1) (0.1 0.1 0.1)\n" +
            " ***Mesh non-orthogonality > 70 found\n" +
            "Failed 1 mesh checks.\n");
    }

    private static string FlipFirstFacetAt(string stlText, int startIdx)
    {
        int loopIdx = stlText.IndexOf("outer loop\n", startIdx, StringComparison.Ordinal);
        int v1Start = loopIdx + "outer loop\n".Length;
        int v1End = stlText.IndexOf('\n', v1Start) + 1;
        int v2End = stlText.IndexOf('\n', v1End) + 1;
        int v3End = stlText.IndexOf('\n', v2End) + 1;
        string v1 = stlText[v1Start..v1End];
        string v2 = stlText[v1End..v2End];
        string v3 = stlText[v2End..v3End];
        return string.Concat(stlText[..v1Start], v1, v3, v2, stlText[v3End..]);
    }

    private static SortedDictionary<string, string> ReadCaseTextFiles(string dir)
    {
        var dict = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (string full in Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories))
        {
            string rel = Path.GetRelativePath(dir, full).Replace('\\', '/');
            if (rel == "hashes.sha256" || rel.EndsWith(".stl", StringComparison.OrdinalIgnoreCase)) continue;
            dict[rel] = BluntSurface.ReadAllTextShared(full);
        }
        return dict;
    }

    private static void AssertEq(string label, string expected, string actual)
    {
        if (!string.Equals(expected, actual, StringComparison.Ordinal))
            throw new InvalidOperationException($"Gmsh self-test failed for {label}: expected '{expected}', got '{actual}'.");
    }

    private static void AssertEqInt(string label, int expected, int actual)
    {
        if (expected != actual)
            throw new InvalidOperationException($"Gmsh self-test failed for {label}: expected {expected}, got {actual}.");
    }

    private static void AssertThrows(string label, Action action)
    {
        try { action(); }
        catch (InvalidOperationException) { return; }
        catch (ContractError) { return; }
        throw new InvalidOperationException($"Gmsh guard failed to reject {label}.");
    }
}
