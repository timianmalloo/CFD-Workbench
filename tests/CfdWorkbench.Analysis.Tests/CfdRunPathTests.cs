using System.Globalization;
using System.Text.RegularExpressions;
using CfdWorkbench.Analysis.CfdRun;
using CfdWorkbench.Analysis.SolverSetup;
using CfdWorkbench.Core.CfdRun;
using CfdWorkbench.Core.SolverSetup;
using static CfdWorkbench.Analysis.Tests.AnalysisChecks;

namespace CfdWorkbench.Analysis.Tests;

/// <summary>
/// The runs-path class (T5 run 233f46f9): every path the product hands an OpenFOAM app must be a name OpenFOAM accepts, or the
/// app exits at start-up with "fileName::stripInvalid() called for invalid fileName" (the distro's etc/controlDict sets the
/// fileName debug switch to 2, which makes it fatal). The product runs root is <c>%LOCALAPPDATA%\CFD Workbench\cfd-runs</c>, and
/// a user profile can hold a space too (<c>%USERPROFILE%</c> named "Jane Doe"). Each check stages real cases under a root with a space in two
/// segments, drives every route through a scripted runner, and judges each path with an independent copy of OpenFOAM's rule
/// under the switches read back from the HOME controlDict the run staged. No solver runs.
/// </summary>
internal static class CfdRunPathTests
{
    private const string Distro = "cfdw-openfoam2512-arm64";

    internal static void Run()
    {
        Check("CfdRunPath_RunsRootWithSpace_Section2D_EveryOpenFoamPathIsValid", Section2DRoute);
        Check("CfdRunPath_RunsRootWithSpace_Wing3D_EveryOpenFoamPathIsValid", Wing3DRoute);
        Check("CfdRunPath_Fr114_ReconstructFailureNamed_CapIsAWriteTime", ReconstructFailureNamed_And_CapIsAWriteTime);
        Check("CfdRunPath_RunsRootWithSpace_EveryMesher_EveryOpenFoamPathIsValid", EveryMesherRoute);
        Check("CfdRunPath_ProductRunsRoot_AndProfileWithSpace_AreValidOpenFoamPaths", ProductRootIsValid);
    }

    /// <summary>
    /// OpenFOAM v2512's rule, copied from src/OpenFOAM/primitives/strings/fileName/fileNameI.H (fileName::valid, read in the
    /// distro): a quote is never valid; whitespace is valid only when it is a space and the allowSpaceInFileName info switch is on.
    /// <c>isspace</c> in the C locale: space, \t, \n, \v, \f, \r.
    /// </summary>
    internal static bool IsValidOpenFoamFileName(string path, bool allowSpace) =>
        path.All(c => c != '"' && c != '\'' && (!" \t\n\v\f\r".Contains(c) || (allowSpace && c == ' ')));

    /// <summary>The allowSpaceInFileName info switch a controlDict sets; absent means the distro's etc/controlDict value, 0.</summary>
    internal static bool AllowSpaceSwitch(string controlDict)
    {
        var block = Regex.Match(controlDict, @"InfoSwitches\s*\{(?<body>[^}]*)\}");
        if (!block.Success) return false;
        var value = Regex.Match(block.Groups["body"].Value, @"\ballowSpaceInFileName\s+(?<v>\w+)\s*;");
        return value.Success && value.Groups["v"].Value is "1" or "true" or "on" or "yes";
    }

    /// <summary>A runs folder the way the factory names one, under a profile and an app folder that both hold a space.</summary>
    private static string SpacedRunsRoot(string root) =>
        Path.Combine(root, "Jane Doe", "AppData", "Local", "CFD Workbench", "cfd-runs", "20261216T042649Z-7486ecc6");

    /// <summary>
    /// Every OpenFOAM app the runner saw (through the /usr/bin/openfoam2512 wrapper): its working directory as WSL sees it
    /// (OpenFOAM records cwd() at start-up), HOME (home() is a fileName) and every /mnt/ argument (-case, gmshToFoam's mesh) must
    /// be valid under the switch the staged HOME controlDict sets. Gmsh is not an OpenFOAM app and is not judged by this rule.
    /// A space is safe only while no shell splits the line, so every child (Gmsh too) starts through <c>wsl.exe -e</c> (no shell,
    /// M3), never with a shell's <c>-c</c>, and a path is always a whole argument, never pasted into a longer one
    /// (<c>cd /mnt/...</c>, <c>-case=/mnt/...</c>).
    /// </summary>
    private static void AssertOpenFoamPathsValid(IReadOnlyList<ProcessRunRequest> seen, string homeDirectory, string route)
    {
        foreach (var r in seen)
        {
            Equal("wsl.exe", r.Executable, $"{route}: the child is wsl.exe");
            Equal(true, r.Arguments.Contains("-e") && !r.Arguments.Contains("-c"), $"{route}: wsl.exe -e starts the app without a shell");
            Equal(false, r.Arguments.Any(a => a.Contains("/mnt/", StringComparison.Ordinal) && !a.StartsWith("/mnt/", StringComparison.Ordinal)
                && !a.StartsWith("HOME=/mnt/", StringComparison.Ordinal)), $"{route}: every path is a whole argument: {string.Join(" | ", r.Arguments)}");
        }
        string dict = File.ReadAllText(Path.Combine(homeDirectory, ".OpenFOAM", "2512", "controlDict"));
        bool allowSpace = AllowSpaceSwitch(dict);
        var openFoam = seen.Where(r => r.Arguments.Contains("/usr/bin/openfoam2512")).ToList();
        Equal(true, openFoam.Count > 0, $"{route}: OpenFOAM apps ran");
        foreach (var r in openFoam)
        {
            string app = r.Arguments[r.Arguments.ToList().IndexOf("/usr/bin/openfoam2512") + 1];
            var paths = new List<(string What, string Path)> { ("working directory", SolverLauncherPolicy.ToWslPath(r.WorkingDirectory)) };
            paths.AddRange(r.Arguments.Where(a => a.StartsWith("HOME=", StringComparison.Ordinal)).Select(a => ("HOME", a["HOME=".Length..])));
            paths.AddRange(r.Arguments.Where(a => a.StartsWith("/mnt/", StringComparison.Ordinal)).Select(a => ("argument", a)));
            Equal(true, paths.Any(p => p.Path.Contains(' ', StringComparison.Ordinal)), $"{route} {app}: the root's space reaches the app");
            foreach (var (what, path) in paths)
                Equal(true, IsValidOpenFoamFileName(path, allowSpace),
                    $"{route} {app}: {what} '{path}' is a fileName OpenFOAM accepts (allowSpaceInFileName {(allowSpace ? 1 : 0)})");
        }
    }

    private static ScriptedRunner Recording(List<ProcessRunRequest> seen) => new(req =>
    {
        seen.Add(req);
        return new ProcessRunResult(0, "Disallowing\nEnd\n", "\tMaximum resident set size (kbytes): 1000\n", false, false, 5);
    });

    private static SubstrateProcessResult Step(LocalCfdRunSubstrate substrate, TypedCaseModel model, SubstrateStageResult stage, SubstrateStepKind kind) =>
        substrate.ExecuteStepAsync(new SubstrateStepRequest(model.ComputeCaseKey(), stage.CaseDirectory, stage.HomeDirectory,
            CfdBackendKind.OpenFoamEsi, kind), CancellationToken.None).GetAwaiter().GetResult();

    /// <summary>The 2D-section route (Ruling 317): blockMesh, checkMesh, the serial solve and the serial flow sample.</summary>
    private static void Section2DRoute()
    {
        string root = NewRoot("section");
        try
        {
            using var session = CfdRunPipelineTests.OpenDefault();
            var model = CfdSubstrateHonestyTests.SectionModel(session);
            var seen = new List<ProcessRunRequest>();
            var substrate = new LocalCfdRunSubstrate(SpacedRunsRoot(root), Recording(seen), SetupOs.Windows, Distro);
            var stage = substrate.StageCaseAsync(model, OpenFoamCaseEmitter.EmitCaseFiles(model), CancellationToken.None).GetAwaiter().GetResult();
            Step(substrate, model, stage, SubstrateStepKind.Mesh);
            Step(substrate, model, stage, SubstrateStepKind.Solve);
            Step(substrate, model, stage, SubstrateStepKind.SampleFlow);
            string[] names = ["blockMesh", "checkMesh", "simpleFoam"];
            Equal("blockMesh,checkMesh,simpleFoam,simpleFoam",
                string.Join(",", seen.Select(r => names.FirstOrDefault(r.Arguments.Contains) ?? "?")), "2D route apps");
            AssertOpenFoamPathsValid(seen, stage.HomeDirectory, "2D section");
        }
        finally { DeleteRoot(root); }
    }

    /// <summary>
    /// The 3D wing route (FR-057): checkMesh on the product's structured mesh (built in this process, so the mesh build itself
    /// hands OpenFOAM no path), decomposePar, mpirun simpleFoam -parallel, reconstructPar, then the parallel flow sample (T4b).
    /// </summary>
    private static void Wing3DRoute()
    {
        string root = NewRoot("wing");
        try
        {
            using var session = CfdRunPipelineTests.OpenDefault();
            var model = CfdRunPipelineTests.BuildSampleModel(session) with { Mesh = CfdCaseModels.StructuredMesh };
            var seen = new List<ProcessRunRequest>();
            var substrate = new LocalCfdRunSubstrate(SpacedRunsRoot(root), Recording(seen), SetupOs.Windows, Distro);
            var stage = substrate.StageCaseAsync(model, OpenFoamCaseEmitter.EmitCaseFiles(model), CancellationToken.None).GetAwaiter().GetResult();
            Equal(true, File.Exists(Path.Combine(stage.CaseDirectory, StructuredCase.DecomposeParDictPath)), "the wing case is decomposed");
            Step(substrate, model, stage, SubstrateStepKind.CheckMesh);
            Step(substrate, model, stage, SubstrateStepKind.Solve);
            Directory.CreateDirectory(Path.Combine(stage.CaseDirectory, "processor0"));   // decomposePar's output, so the sample runs in parallel
            Step(substrate, model, stage, SubstrateStepKind.SampleFlow);
            string[] names = ["checkMesh", "decomposePar", "reconstructPar", "mpirun"];
            Equal("checkMesh,decomposePar,mpirun,reconstructPar,mpirun",
                string.Join(",", seen.Select(r => names.FirstOrDefault(r.Arguments.Contains) ?? "?")), "3D route apps");
            AssertOpenFoamPathsValid(seen, stage.HomeDirectory, "3D wing");
        }
        finally { DeleteRoot(root); }
    }

    /// <summary>FR-114: a reconstructPar failure after a clean solve is named as reconstructPar's, not the solver's, and a cap is a write time.</summary>
    private static void ReconstructFailureNamed_And_CapIsAWriteTime()
    {
        string root = NewRoot("reconstruct");
        try
        {
            using var session = CfdRunPipelineTests.OpenDefault();
            var model = CfdRunPipelineTests.BuildSampleModel(session) with { Mesh = CfdCaseModels.StructuredMesh };
            var substrate = new LocalCfdRunSubstrate(SpacedRunsRoot(root), new ScriptedRunner(req =>
                req.Arguments.Contains("reconstructPar")
                    ? new ProcessRunResult(1, "", "--> FOAM FATAL ERROR: No times selected", false, false, 5)
                    : new ProcessRunResult(0, "Disallowing\nEnd\n", "\tMaximum resident set size (kbytes): 1000\n", false, false, 5)), SetupOs.Windows, Distro);
            var stage = substrate.StageCaseAsync(model, OpenFoamCaseEmitter.EmitCaseFiles(model), CancellationToken.None).GetAwaiter().GetResult();
            var solve = Step(substrate, model, stage, SubstrateStepKind.Solve);
            Equal(true, solve.ExitCode != 0, "the failed rebuild fails the step");
            Equal(string.Format(CultureInfo.InvariantCulture, LocalCfdRunSubstrate.ReconstructFailedFormat, 1), solve.FailureReason, "the cause names reconstructPar");

            foreach (int cap in new[] { 20, 60, 2000, 6000, 1001 })
            {
                string dict = OpenFoamCaseEmitter.EmitCaseFiles(model with { MaxIterations = cap })["system/controlDict"];
                int interval = int.Parse(System.Text.RegularExpressions.Regex.Match(dict, @"writeInterval\s+(\d+);").Groups[1].Value, CultureInfo.InvariantCulture);
                Equal(0, cap % interval, $"a cap of {cap} is a write time (interval {interval})");
            }

            // The product's default caps keep the interval they had (Math.Max(50, cap / 4)), so a default run's controlDict is unchanged.
            foreach (int cap in new[] { 2000, 2500, 3000, 6000 })
            {
                string dict = OpenFoamCaseEmitter.EmitCaseFiles(model with { MaxIterations = cap })["system/controlDict"];
                int interval = int.Parse(Regex.Match(dict, @"writeInterval\s+(\d+);").Groups[1].Value, CultureInfo.InvariantCulture);
                Equal(Math.Max(50, cap / 4), interval, $"the interval of the default cap {cap} is unchanged");
            }
        }
        finally { DeleteRoot(root); }
    }

    /// <summary>The other meshers a case may name (Ruling 315): Gmsh with gmshToFoam, cfMesh, and blockMesh with snappyHexMesh.</summary>
    private static void EveryMesherRoute()
    {
        const string boundary =
            "3\n(\n    farfield\n    {\n        type            patch;\n        nFaces          1;\n        startFace       0;\n    }\n" +
            "    symmetry\n    {\n        type            patch;\n        nFaces          1;\n        startFace       1;\n    }\n" +
            "    wing\n    {\n        type            patch;\n        nFaces          1;\n        startFace       2;\n    }\n)\n";
        foreach (var mesher in new[] { MeshGenerator.Gmsh, MeshGenerator.CfMesh, MeshGenerator.SnappyHexMesh })
        {
            string root = NewRoot(mesher.ToString());
            try
            {
                using var session = CfdRunPipelineTests.OpenDefault();
                var sample = CfdRunPipelineTests.BuildSampleModel(session);
                var model = sample with { Mesh = sample.EffectiveMesh with { Mesher = mesher } };
                var seen = new List<ProcessRunRequest>();
                var runner = new ScriptedRunner(req =>
                {
                    seen.Add(req);
                    if (req.Arguments.Contains("gmshToFoam"))
                    {
                        Directory.CreateDirectory(Path.Combine(req.WorkingDirectory, "constant", "polyMesh"));
                        File.WriteAllText(Path.Combine(req.WorkingDirectory, "constant", "polyMesh", "boundary"), boundary);
                    }
                    return new ProcessRunResult(0, "Disallowing\nEnd\n", "\tMaximum resident set size (kbytes): 1000\n", false, false, 5);
                });
                var substrate = new LocalCfdRunSubstrate(SpacedRunsRoot(root), runner, SetupOs.Windows, Distro);
                var stage = substrate.StageCaseAsync(model, OpenFoamCaseEmitter.EmitCaseFiles(model), CancellationToken.None).GetAwaiter().GetResult();
                Step(substrate, model, stage, SubstrateStepKind.Mesh);
                Equal(true, seen.Any(r => r.Arguments.Contains("checkMesh")), $"{mesher}: the route reaches checkMesh");
                AssertOpenFoamPathsValid(seen, stage.HomeDirectory, mesher.ToString());
            }
            finally { DeleteRoot(root); }
        }
    }

    /// <summary>
    /// The product's own root, as <see cref="LocalCfdRunSubstrateFactory.DefaultRunsRoot"/> names it on this computer, and the same
    /// root under a profile with a space, are valid under the controlDict every run stages (a path only; nothing is written).
    /// </summary>
    private static void ProductRootIsValid()
    {
        bool allowSpace = AllowSpaceSwitch(SolverLauncherPolicy.EmitUserControlDict());
        string product = Path.Combine(LocalCfdRunSubstrateFactory.DefaultRunsRoot(), "20261216T042649Z-7486ecc6", "runs", new string('a', 64));
        Equal(true, product.Contains("CFD Workbench", StringComparison.Ordinal), "the product root holds a space");
        Equal(true, IsValidOpenFoamFileName(SolverLauncherPolicy.ToWslPath(product), allowSpace), "the product runs root is a valid OpenFOAM path");
        string profile = Path.Combine(@"C:\", "Users", "Jane Doe", "AppData", "Local", "CFD Workbench", "cfd-runs", "20261216T042649Z-7486ecc6", "runs", new string('a', 64));
        Equal(true, IsValidOpenFoamFileName(SolverLauncherPolicy.ToWslPath(profile), allowSpace), "a profile with a space is a valid OpenFOAM path");
        // The rule's other half stays: a quote is never valid, so the copy above cannot pass by accepting everything.
        Equal(false, IsValidOpenFoamFileName("/mnt/c/runs/O'Brien/x", allowSpace: true), "a quote is never a valid OpenFOAM fileName");
        Equal(false, IsValidOpenFoamFileName("/mnt/c/a b/x", allowSpace: false), "a space is invalid while the switch is off");
    }

    private static string NewRoot(string tag) =>
        Path.Combine(StripFixtureTests.RepoRoot(), ".tmp-cfd", "tests", "runs path " + tag + "-" + Guid.NewGuid().ToString("N")[..8]);

    private static void DeleteRoot(string root)
    {
        try { if (Directory.Exists(root)) Directory.Delete(root, recursive: true); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    private sealed class ScriptedRunner(Func<ProcessRunRequest, ProcessRunResult> handler) : IProcessRunner
    {
        public Task<ProcessRunResult> RunAsync(ProcessRunRequest request, CancellationToken cancellationToken) => Task.FromResult(handler(request));
    }
}
