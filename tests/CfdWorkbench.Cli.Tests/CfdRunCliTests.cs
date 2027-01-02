using System.Globalization;
using System.Text;
using System.Text.Json;
using CfdWorkbench.Analysis;
using CfdWorkbench.Analysis.CfdRun;
using CfdWorkbench.Cli;
using CfdWorkbench.Core;
using CfdWorkbench.Core.Assistant;
using CfdWorkbench.Core.CfdRun;

/// <summary>
/// Red-first CLI tests for `cfd-workbench cfd-run emit|status|harvest --json` (docs/design/cfd-run-pipeline.md §7.3, §9).
/// Proves CLI-01 runKey/caseModelHash/meshHash/Converged-label parity with Core and zero-PII output.
/// </summary>
internal static class CfdRunCliTests
{
    public static async Task<int> RunAsync()
    {
        int failures = 0;
        failures += await RunCheckAsync("Cli_CfdRun_EmitStatusHarvest_ParityWithCore", EmitStatusHarvest_ParityWithCoreAsync);
        failures += await RunCheckAsync("Cli_CfdRun_LegacySu2Status", LegacySu2StatusAsync);
        failures += await RunCheckAsync("Cli_CfdRun_WallTreatmentOverride_R1DefaultPreserved_And_SpaldingOptIn", WallTreatmentOverrideAsync);
        failures += await RunCheckAsync("Cli_CfdRun_FirstCell_RefusesUnflaggedAndInvalid", FirstCellRefusalsAsync);
        failures += await RunCheckAsync("Cli_CfdRun_NoMesherFlag_UsesStructuredRoute", NoMesherFlagAsync);
        failures += await RunCheckAsync("Cli_CfdRun_Interrupted_ListsAndRefusesWithoutAScan", InterruptedAsync);
        failures += await RunCheckAsync("Cli_CfdRun_EmitSu2Section_RefusedAndWritesNothing", EmitSu2SectionAsync);
        failures += await RunCheckAsync("Cli_CfdRun_EmitIntoAFolderWithResults_RefusedAndWritesNothing", EmitIntoResultsAsync);
        failures += await RunCheckAsync("Cli_CfdRun_Harvest_ReadsTheLogOfTheParallelSolve", HarvestParallelLogAsync);
        failures += await RunCheckAsync("Cli_CfdRun_Harvest_RefusesACaseOfAnotherMesher", HarvestOfAnotherCaseAsync);
        failures += await RunCheckAsync("Cli_CfdRun_Harvest_TakesTheIdentityFromTheFoldersRecord", HarvestIdentityAsync);
        failures += await RunCheckAsync("Cli_CfdRun_FirstCell_30Kn_EmittedAndStagedKeys", FirstCellOverrideAsync);
        failures += await RunCheckAsync("Cli_CfdRun_ProjectWater_MatchesSingleRule_BriefGoalBrackishAndFlags", ProjectWaterMatchesSingleRuleAsync);
        return failures;
    }

    private static async Task<int> RunCheckAsync(string name, Func<Task> body)
    {
        try
        {
            await body();
            Console.WriteLine("PASS " + name);
            return 0;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"FAIL {name} {ex.GetType().Name}: {ex.Message}");
            return 1;
        }
    }

    private static async Task LegacySu2StatusAsync()
    {
        string dir = TestTemp.NewDirectory("cfdrun-old-su2-");
        try
        {
            string project = Path.Combine(dir, "legacy.cfdw.json");
            using var session = new AuthoringSession();
            session.Open(Cli.ExampleBytes(), Guid.NewGuid().ToString("D"), false);
            var water = WaterTable.At(OperatingPoints.DefaultTemperatureC, OperatingPoints.SaltSalinityGPerKg);
            foreach (var backend in new[] { CfdBackendKind.OpenFoamEsi, CfdBackendKind.Su2 })
            {
                var model = CfdCaseModels.Wing(session, backend, OperatingPoints.Custom(7, 3, 0.5), water);
                session.RecordCfdRun(CfdWorkbench.Tests.Shared.CfdRunFakes.LegacyCompleted(model));
            }
            await File.WriteAllBytesAsync(project, session.SaveImage());
            var output = new StringWriter();
            if (await Cli.RunAsync(["cfd-run", "status", project, "--json"], output) != 0)
                throw new Exception(output.ToString());
            using var doc = JsonDocument.Parse(output.ToString());
            var runs = doc.RootElement.GetProperty("runs").EnumerateArray().ToArray();
            JsonElement Row(string backend) => runs.Single(r => r.GetProperty("backend").GetString()!.StartsWith(backend, StringComparison.Ordinal));
            var foam = Row("openfoam-esi");
            if (!foam.GetProperty("meshGatePassed").GetBoolean() || !foam.GetProperty("residualSummary").GetProperty("criterionMet").GetBoolean())
                throw new Exception("lost the OpenFOAM verdicts");
            var su2 = Row("su2");
            var summary = su2.GetProperty("residualSummary");
            var gate = su2.GetProperty("meshGatePassed");
            var met = summary.GetProperty("criterionMet");
            if (gate.ValueKind != JsonValueKind.Null || met.ValueKind != JsonValueKind.False ||
                summary.GetProperty("clWindowMean").GetDouble() != 0.5 ||
                !su2.GetProperty("stateDisplay").GetString()!.Contains("convergence not judged", StringComparison.Ordinal))
                throw new Exception($"SU2 criterionMet={met.GetRawText()} meshGatePassed={gate.GetRawText()}");
        }
        finally { Directory.Delete(dir, recursive: true); }
    }

    private static async Task EmitStatusHarvest_ParityWithCoreAsync()
    {
        string tempRoot = TestTemp.NewDirectory("cfdrun-cli-");
        string projPath = Path.Combine(tempRoot, "wing.cfdw.json");
        string emitDir = Path.Combine(tempRoot, "emitted-of");
        try
        {
            // 1. Save a default project file.
            using (var session = new AuthoringSession())
            {
                session.Open(Cli.ExampleBytes(), Guid.NewGuid().ToString("D"), false);
                await File.WriteAllBytesAsync(projPath, session.SaveImage());
            }

            // 2. `cfd-run emit <project> --backend openfoam --out <dir> --alpha 3.5 --speed 7.0 --json`
            var output = new StringWriter();
            int exit = await Cli.RunAsync(["cfd-run", "emit", projPath, "--backend", "openfoam", "--out", emitDir, "--alpha", "3.5", "--speed", "7.0", "--json"], output);
            if (exit != 0) throw new Exception($"cfd-run emit returned {exit}: {output}");

            string emitKey, emitMeshHash, emitModelHash;
            using (var doc = JsonDocument.Parse(output.ToString()))
            {
                var root = doc.RootElement;
                emitKey = root.GetProperty("runKey").GetString()!;
                emitMeshHash = root.GetProperty("meshHash").GetString()!;
                emitModelHash = root.GetProperty("caseModelHash").GetString()!;
                if (emitKey.Length != 64 || emitMeshHash.Length != 64 || emitModelHash.Length != 64)
                    throw new Exception("Hashes must be 64-char hex");
                if (!File.Exists(Path.Combine(emitDir, "cfdw-manifest.json")))
                    throw new Exception("cfdw-manifest.json not emitted");
                if (!File.Exists(Path.Combine(emitDir, "system", "controlDict")))
                    throw new Exception("system/controlDict not emitted");
            }

            // Verify CLI-01 parity: emitting again at alpha 5.0 yields SAME meshHash and DIFFERENT runKey!
            string emitDir2 = Path.Combine(tempRoot, "emitted-of-a5");
            output.GetStringBuilder().Clear();
            exit = await Cli.RunAsync(["cfd-run", "emit", projPath, "--backend", "openfoam", "--out", emitDir2, "--alpha", "5.0", "--speed", "7.0", "--json"], output);
            if (exit != 0) throw new Exception($"cfd-run emit alpha 5 returned {exit}: {output}");
            using (var doc2 = JsonDocument.Parse(output.ToString()))
            {
                if (doc2.RootElement.GetProperty("meshHash").GetString() != emitMeshHash)
                    throw new Exception("meshHash must stay identical across angles at held speed");
                if (doc2.RootElement.GetProperty("runKey").GetString() == emitKey)
                    throw new Exception("runKey must differ across angles");
            }

            // 3. Populate valid OpenFOAM outputs in emitDir and run `cfd-run harvest`.
            WriteValidOpenFoamOutputs(emitDir, "840");
            string solverLog = Path.Combine(emitDir, "log.simpleFoam");
            await File.WriteAllTextAsync(solverLog, CfdWorkbench.Tests.Shared.FakeCfdRunSubstrate.SolverLog(840) + "End\n\n\tExit status: 0\n");
            string runId = Guid.NewGuid().ToString("D");
            output.GetStringBuilder().Clear();
            exit = await Cli.RunAsync(["cfd-run", "harvest", projPath, "--case", emitDir, "--run-id", runId, "--alpha", "3.5", "--speed", "7.0", "--json"], output);
            if (exit != 0) throw new Exception($"cfd-run harvest returned {exit}: {output}");
            using (var harvDoc = JsonDocument.Parse(output.ToString()))
            {
                var r = harvDoc.RootElement;
                if (r.GetProperty("runKey").GetString() != emitKey)
                    throw new Exception($"harvest runKey {r.GetProperty("runKey").GetString()} != emit runKey {emitKey}");
                if (r.GetProperty("state").GetString() != "Completed")
                    throw new Exception($"expected Completed, got {r.GetProperty("state").GetString()}");
                // A harvest measures no mesh, so it carries no Converged label even when the residual criterion is met.
                string? conv = r.GetProperty("convergedLabel").GetString();
                if (conv is not null)
                    throw new Exception($"a harvest without a mesh gate printed a Converged label: {conv}");
                if (!r.GetProperty("residualSummary").GetProperty("criterionMet").GetBoolean())
                    throw new Exception("expected the residual criterion met on the valid outputs");
                // FR-072: the y+ p95 says how it was measured; this fixture's yPlus.dat carries a p95 column.
                if (r.GetProperty("yPlusP95Basis").GetString() != "yplus-dat")
                    throw new Exception($"yPlusP95Basis {r.GetProperty("yPlusP95Basis")} != yplus-dat");
            }

            // 3b. G-03: the same folder without its solver log is never called complete, and the output says why.
            File.Delete(solverLog);
            output.GetStringBuilder().Clear();
            exit = await Cli.RunAsync(["cfd-run", "harvest", projPath, "--case", emitDir, "--run-id", runId, "--alpha", "3.5", "--speed", "7.0", "--json"], output);
            using (var noLog = JsonDocument.Parse(output.ToString()))
            {
                var r = noLog.RootElement;
                if (exit != 0 || r.GetProperty("residualSummary").GetProperty("criterionMet").GetBoolean() || r.GetProperty("state").GetString() != "CompletedResidualNotMet"
                    || r.GetProperty("criterionShortfall").GetString() != "the solver log was not read to its end")
                    throw new Exception($"a harvest without the solver log returned {exit}: {output}");
            }

            // 4. `cfd-run status <project> --json` succeeds cleanly.
            output.GetStringBuilder().Clear();
            exit = await Cli.RunAsync(["cfd-run", "status", projPath, "--json"], output);
            if (exit != 0) throw new Exception($"cfd-run status returned {exit}: {output}");
            using (var stDoc = JsonDocument.Parse(output.ToString()))
            {
                if (stDoc.RootElement.GetProperty("runs").ValueKind != JsonValueKind.Array)
                    throw new Exception("expected runs array in status JSON");
            }

            // 5. Invalid subcommand/args return non-zero exit code 2.
            output.GetStringBuilder().Clear();
            exit = await Cli.RunAsync(["cfd-run", "bogus"], output);
            if (exit != 2) throw new Exception($"expected exit 2 on invalid subcommand, got {exit}");

            // 6. Grid-study options belong to the structured wing mesh: refused on another mesher or a 2D section, not ignored.
            foreach (string[] other in new[] { new[] { "--mesher", "gmsh" }, ["--mesher", "structured", "--section", "root"] })
            {
                output.GetStringBuilder().Clear();
                exit = await Cli.RunAsync(["cfd-run", "run", projPath, "--out", "x", "--runs", "y", "--core-cells", "22", .. other], output);
                if (exit != 2 || !output.ToString().Contains("CFD-CASE-STUDY", StringComparison.Ordinal))
                    throw new Exception($"a grid study with {string.Join(' ', other)} returned {exit}: {output}");
            }
            output.GetStringBuilder().Clear();
            exit = await Cli.RunAsync(["cfd-run", "run", projPath, "--out", "x", "--runs", "y", "--mesher", "structured", "--core-cells", "-3"], output);
            if (exit != 2) throw new Exception($"a negative cell count returned {exit}: {output}");
            // FR-074: a whole-mesh refinement is a study option too, and the stop rule's bands belong to a run.
            output.GetStringBuilder().Clear();
            exit = await Cli.RunAsync(["cfd-run", "run", projPath, "--out", "x", "--runs", "y", "--mesher", "gmsh", "--refine", "1.15"], output);
            if (exit != 2 || !output.ToString().Contains("CFD-CASE-STUDY", StringComparison.Ordinal))
                throw new Exception($"a refinement on gmsh returned {exit}: {output}");
            output.GetStringBuilder().Clear();
            exit = await Cli.RunAsync(["cfd-run", "harvest", projPath, "--case", "c", "--run-id", Guid.NewGuid().ToString(), "--cl-band", "1e-4"], output);
            if (exit != 2) throw new Exception($"a Cl band on harvest returned {exit}: {output}");
            foreach (string[] limit in (string[][])[["harvest", projPath, "--case", "c", "--run-id", Guid.NewGuid().ToString()], ["run", projPath, "--out", "x", "--runs", "y", "--mesher", "structured"]])
            {
                foreach (string value in (string[])(limit[0] == "run" ? ["0", "-5", "2.5"] : ["4000"]))
                {
                    output.GetStringBuilder().Clear();
                    exit = await Cli.RunAsync(["cfd-run", .. limit, "--max-iterations", value], output);
                    if (exit != 2) throw new Exception($"--max-iterations {value} on {limit[0]} returned {exit}: {output}");
                }
            }
        }
        finally
        {
            if (Directory.Exists(tempRoot)) Directory.Delete(tempRoot, recursive: true);
        }
    }

    private static async Task FirstCellRefusalsAsync()
    {
        foreach (string verb in new[] { "emit", "run" })
        {
            async Task Refused(string code, params string[] options)
            {
                var output = new StringWriter();
                int exit = await Cli.RunAsync(["cfd-run", verb, "example", "--json", .. options], output);
                string text = output.ToString();
                if (exit != 2 || !Lab01CopyLint.CheckText(text).Passed)
                    throw new Exception($"{verb} {string.Join(' ', options)} expected exit 2 and {code}, got {exit}: {text}");
                using var doc = JsonDocument.Parse(text);
                if (doc.RootElement.GetProperty("code").GetString() != code) throw new Exception(text);
            }

            // The closing-tip mesher is offered to nobody before its last slice, also not as an experiment (FR-376).
            foreach (string[] asked in new string[][] { ["--mesher", "closing-tip"], ["--mesher", "closing-tip", "--experiment"] })
            {
                string folder = Path.Combine(Path.GetTempPath(), "cfdrun-closing-" + Guid.NewGuid().ToString("N"));
                int exit = await Cli.RunAsync(["cfd-run", verb, "example", "--json", "--out", folder, .. asked], new StringWriter());
                if (exit != 2 || Directory.Exists(folder)) throw new Exception($"{verb} {string.Join(' ', asked)} expected exit 2 and nothing written, got {exit}");
            }
            await Refused("CFD-FIRST-CELL-OVERRIDE", "--first-cell", "1.15um");
            await Refused("CFD-FIRST-CELL-INVALID", "--experiment", "--first-cell");
            foreach (string value in new[] { "0", "nan", "Infinity", "5mm", "0.499um", "100.001µm", "1,15um", "--json" })
                await Refused("CFD-FIRST-CELL-INVALID", "--experiment", "--first-cell", value);
        }
    }

    /// <summary>FR-197: the list names the run by its design; no process may start in this harness, so each scan fails and each act is refused with the folder as it was.</summary>
    private static async Task InterruptedAsync()
    {
        string root = TestTemp.NewDirectory("cfdrun-interrupted-");
        try
        {
            string folder = Path.Combine(root, "runs", "key-1"), log = Path.Combine(folder, CfdRunLog.FileName), id = Guid.NewGuid().ToString("D"), hash = new string('a', 64);
            Directory.CreateDirectory(folder);
            string line = JsonSerializer.Serialize(new { schemaVersion = 1, @event = "started", runId = id, atUtc = new DateTime(2026, 12, 30, 14, 2, 0, DateTimeKind.Utc), runKey = "key-1", caseModelHash = hash, meshHash = hash, acceptedId = "a", surfaceHash = hash, distro = "d", designName = "Race 90" }) + "\n";
            await File.WriteAllTextAsync(log, line);
            async Task<(int Exit, string Text)> Run(params string[] options)
            {
                var output = new StringWriter();
                return (await Cli.RunAsync(["cfd-run", "interrupted", .. options, "--json"], output), output.ToString());
            }
            var (exit, text) = await Run("--runs", root);
            using (var doc = JsonDocument.Parse(text))
            {
                var run = doc.RootElement.GetProperty("runs").EnumerateArray().Single();
                if (exit != 0 || run.GetProperty("runId").GetString() != id || run.GetProperty("liveProcesses").ValueKind != JsonValueKind.Null || !run.GetProperty("text").GetString()!.Contains("\"Race 90\"", StringComparison.Ordinal))
                    throw new Exception($"the list returned {exit}: {text}");
            }
            foreach (string act in new[] { "--close", "--delete" })
            {
                (exit, text) = await Run("--runs", root, act, id);
                if (exit != 2 || !text.Contains("CFD-RUN-ACT-REFUSED", StringComparison.Ordinal) || await File.ReadAllTextAsync(log) != line) throw new Exception($"{act} without a scan returned {exit}: {text}");
            }
            foreach (string[] wrong in new[] { new[] { "--runs", root, "--close", id, "--delete", id }, ["--close", id], ["--runs"], ["--runs", root, "--other", "x"] })
                if ((await Run(wrong)).Exit != 2) throw new Exception("not refused: " + string.Join(' ', wrong));
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    /// <summary>S-03a (Ruling 400): the SU2 emitter has no section case, so the pair is refused before the output folder is made; a wing still emits.</summary>
    private static async Task EmitSu2SectionAsync()
    {
        string root = TestTemp.NewDirectory("cfdrun-su2-section-");
        try
        {
            string dir = Path.Combine(root, "section");
            var output = new StringWriter();
            int exit = await Cli.RunAsync(["cfd-run", "emit", "example", "--backend", "su2", "--section", "root", "--out", dir, "--json"], output);
            using var doc = JsonDocument.Parse(output.ToString());
            if (exit == 0 || !doc.RootElement.TryGetProperty("code", out var code) || code.GetString() != "CFD-BACKEND-UNSUPPORTED")
                throw new Exception($"an SU2 section returned {exit}: {output}");
            if (Directory.Exists(dir)) throw new Exception("the refused emit made its output folder");

            string wing = Path.Combine(root, "wing");
            exit = await Cli.RunAsync(["cfd-run", "emit", "example", "--backend", "su2", "--out", wing, "--json"], new StringWriter());
            if (exit != 0 || !File.Exists(Path.Combine(wing, "case.cfg"))) throw new Exception($"an SU2 wing returned {exit}");
            string name = File.ReadLines(Path.Combine(wing, "case.cfg"))
                .FirstOrDefault(line => line.StartsWith("RESTART_FILENAME=", StringComparison.Ordinal))?.Split('=')[1].Trim() ?? "restart.dat";
            await File.WriteAllTextAsync(Path.Combine(wing, name), "checkpoint");
            output.GetStringBuilder().Clear();
            exit = await Cli.RunAsync(["cfd-run", "emit", "example", "--backend", "su2", "--out", wing, "--json"], output);
            if (exit != 2 || !output.ToString().Contains("CFD-EMIT-RESULTS", StringComparison.Ordinal))
                throw new Exception($"emit overwrote a case with {name}");
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    /// <summary>A second emit would give the outputs of one case the identity of another, so a folder with anything a step wrote is refused, and no byte changes.</summary>
    private static async Task EmitIntoResultsAsync()
    {
        string root = TestTemp.NewDirectory("cfdrun-emit-solved-");
        try
        {
            async Task<(int Exit, string Text)> Run(string verb, string dir, params string[] options)
            {
                var output = new StringWriter();
                string[] paths = verb == "emit" ? ["--out", dir] : ["--case", dir, "--run-id", Guid.NewGuid().ToString("D")];
                return (await Cli.RunAsync(["cfd-run", verb, "example", .. paths, "--json", .. options], output), output.ToString());
            }
            static string Bytes(string dir) => string.Join("\n", Directory.GetFiles(dir, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal).Select(f => f + " " + CfdOutputHarvester.ComputeFileBlake3(f)));

            // The harm, end to end: solve at 7 m/s, emit 8 m/s over it, harvest 8 m/s.
            string solved = Path.Combine(root, "solved");
            if ((await Run("emit", solved)).Exit != 0) throw new Exception("the first emit failed");
            WriteValidOpenFoamOutputs(solved, "840");
            await File.WriteAllTextAsync(Path.Combine(solved, "log.simpleFoam"), CfdWorkbench.Tests.Shared.FakeCfdRunSubstrate.SolverLog(840) + "End\n");
            string before = Bytes(solved);
            var second = await Run("emit", solved, "--speed", "8");
            var harvested = await Run("harvest", solved, "--speed", "8");
            if (second.Exit != 2 || !second.Text.Contains("CFD-EMIT-RESULTS", StringComparison.Ordinal) || !Lab01CopyLint.CheckText(second.Text).Passed || Bytes(solved) != before || harvested.Exit == 0)
                throw new Exception($"a second case over a solved one returned {second.Exit}: {second.Text} and its harvest {harvested.Exit}: {harvested.Text}");

            // A runs folder inside that case is refused by the case's name before anything is written.
            string inside = Path.Combine(solved, "processor0"), project = Path.Combine(root, "inside.cfdw.json");
            var nested = new StringWriter();
            int nestedExit = await Cli.RunAsync(["cfd-run", "run", "example", "--out", project, "--runs", inside, "--section", "root", "--distro", "cfdw-nosuch-distro-test", "--json"], nested);
            if (nestedExit != 2 || !nested.ToString().Contains("CFD-SETUP-RUNS-FOLDER", StringComparison.Ordinal) || !nested.ToString().Contains("inside the case folder", StringComparison.Ordinal) || Directory.Exists(inside) || File.Exists(project) || Bytes(solved) != before)
                throw new Exception($"a runs folder inside a case returned {nestedExit}: {nested}");

            foreach (string made in new[] { "500/U", "postProcessing/forceCoeffs/0/coefficient.dat", "processor0/0/U", "constant/polyMesh/points", "log.checkMesh", CfdRunLog.FileName, "history.csv", "surface_flow.csv", "restart_flow.dat" })
            {
                string dir = Path.Combine(root, Guid.NewGuid().ToString("N")), file = Path.Combine(dir, made);
                Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                await File.WriteAllTextAsync(file, "x");
                var (exit, text) = await Run("emit", dir);
                if (exit != 2 || !text.Contains("CFD-EMIT-RESULTS", StringComparison.Ordinal) || Directory.GetFiles(dir, "*", SearchOption.AllDirectories).Length != 1) throw new Exception($"a folder with {made} returned {exit}: {text}");
            }

            // A case that nothing was run in is emitted again, as before.
            string fresh = Path.Combine(root, "fresh");
            if ((await Run("emit", fresh)).Exit != 0 || (await Run("emit", fresh, "--speed", "8")).Exit != 0) throw new Exception("an unsolved case is not emitted again");
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    /// <summary>A wing is solved with mpirun and its log is named so; harvest reads that one, and the serial one where it is the only one.</summary>
    private static async Task HarvestParallelLogAsync()
    {
        string root = TestTemp.NewDirectory("cfdrun-parallel-log-");
        try
        {
            string whole = CfdWorkbench.Tests.Shared.FakeCfdRunSubstrate.SolverLog(840) + "End\n", cut = CfdWorkbench.Tests.Shared.FakeCfdRunSubstrate.SolverLog(400);
            async Task Harvest(string what, bool met, string[] options, params (string Name, string Text)[] logs)
            {
                string dir = Path.Combine(root, Guid.NewGuid().ToString("N"));
                var output = new StringWriter();
                if (await Cli.RunAsync(["cfd-run", "emit", "example", "--out", dir, "--json", .. options], output) != 0) throw new Exception($"emit: {output}");
                WriteValidOpenFoamOutputs(dir, "840");
                foreach (var (name, text) in logs) await File.WriteAllTextAsync(Path.Combine(dir, name), text);
                output.GetStringBuilder().Clear();
                int exit = await Cli.RunAsync(["cfd-run", "harvest", "example", "--case", dir, "--run-id", Guid.NewGuid().ToString("D"), "--json", .. options], output);
                using var doc = JsonDocument.Parse(output.ToString());
                if (exit != 0 || doc.RootElement.GetProperty("state").GetString() != (met ? "Completed" : "CompletedResidualNotMet")) throw new Exception($"{what} returned {exit}: {output}");
            }
            await Harvest("a wing with its parallel log", true, [], ("log.mpirun", whole));
            await Harvest("a wing whose parallel log was cut", false, [], ("log.mpirun", cut), ("log.simpleFoam", whole));
            await Harvest("a wing solved by hand", true, [], ("log.simpleFoam", whole));
            await Harvest("a serial case beside a parallel log", false, ["--mesher", "gmsh"], ("log.mpirun", whole));
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    /// <summary>FR-231: with no --mesher the wing is meshed on the product's structured route; a section and an SU2 case are as before.</summary>
    private static async Task NoMesherFlagAsync()
    {
        string root = TestTemp.NewDirectory("cfdrun-no-mesher-");
        try
        {
            async Task<(int Exit, string Text, string Dir)> Run(string verb, params string[] options)
            {
                var output = new StringWriter();
                string dir = Path.Combine(root, Guid.NewGuid().ToString("N"));
                string[] paths = verb == "emit" ? ["--out", dir] : ["--out", Path.Combine(root, "run.cfdw.json"), "--runs", dir];
                return (await Cli.RunAsync(["cfd-run", verb, "example", .. paths, "--json", .. options], output), output.ToString(), dir);
            }
            async Task<(string Key, string Mesh, string Dir)> Emit(params string[] options)
            {
                var (exit, text, dir) = await Run("emit", options);
                if (exit != 0) throw new Exception($"emit {string.Join(' ', options)} returned {exit}: {text}");
                using var doc = JsonDocument.Parse(text);
                return (doc.RootElement.GetProperty("runKey").GetString()!, doc.RootElement.GetProperty("meshHash").GetString()!, dir);
            }

            var bare = await Emit();
            if (!File.Exists(Path.Combine(bare.Dir, StructuredCase.DictPath))) throw new Exception("emit with no --mesher wrote no structuredMeshDict");
            if (bare.Key != (await Emit("--mesher", "structured")).Key) throw new Exception("emit with no --mesher is not the structured case");
            if (bare.Key == (await Emit("--mesher", "gmsh")).Key) throw new Exception("--mesher gmsh no longer selects gmsh");

            // run: a grid study belongs to the structured route, so it is refused on another one, before the speed is looked at.
            var study = await Run("run", "--refine", "1.15", "--speed", "40");
            if (!study.Text.Contains("CFD-SETUP-SPEED", StringComparison.Ordinal)) throw new Exception($"run with no --mesher is not on the structured route: {study.Text}");

            // A section case has its own mesher, and SU2 its own model: neither takes the default.
            using var session = new AuthoringSession();
            session.Open(Cli.ExampleBytes(), Guid.NewGuid().ToString("D"), true);
            var (op, water) = (OperatingPoints.Custom(7.0, 3.0, 0.5), WaterTable.At(OperatingPoints.DefaultTemperatureC, OperatingPoints.SaltSalinityGPerKg));
            if ((await Emit("--section", "root")).Mesh != CfdCaseModels.Section(session, 0, op, water).ComputeMeshHash()) throw new Exception("--section changed its case");
            if ((await Emit("--backend", "su2")).Mesh != CfdCaseModels.Wing(session, CfdBackendKind.Su2, op, water).ComputeMeshHash()) throw new Exception("--backend su2 changed its case");
            foreach (string[] other in new[] { new[] { "--section", "root" }, ["--backend", "su2"] })
            {
                var refused = await Run("run", ["--refine", "1.15", .. other]);
                if (refused.Exit != 2 || !refused.Text.Contains("CFD-CASE-STUDY", StringComparison.Ordinal))
                    throw new Exception($"a grid study with {string.Join(' ', other)} returned {refused.Exit}: {refused.Text}");
            }
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    /// <summary>A harvest prints the identity it builds from its options, so it refuses a folder that those options did not emit.</summary>
    private static async Task HarvestOfAnotherCaseAsync()
    {
        string root = TestTemp.NewDirectory("cfdrun-harvest-");
        try
        {
            async Task<(int Exit, string Text)> Run(string verb, string dir, params string[] options)
            {
                var output = new StringWriter();
                string[] paths = verb == "emit" ? ["--out", dir] : ["--case", dir, "--run-id", Guid.NewGuid().ToString("D")];
                return (await Cli.RunAsync(["cfd-run", verb, "example", .. paths, "--json", .. options], output), output.ToString());
            }
            async Task<(string Dir, string Key)> Emit(params string[] options)
            {
                string dir = Path.Combine(root, Guid.NewGuid().ToString("N"));
                var (exit, text) = await Run("emit", dir, options);
                if (exit != 0) throw new Exception($"emit {string.Join(' ', options)} returned {exit}: {text}");
                WriteValidOpenFoamOutputs(dir, "840");
                using var doc = JsonDocument.Parse(text);
                return (dir, doc.RootElement.GetProperty("runKey").GetString()!);
            }
            async Task Refused(string what, string dir, params string[] options)
            {
                var (exit, text) = await Run("harvest", dir, options);
                if (exit != 2 || !text.Contains("CFD-HARVEST-CASE", StringComparison.Ordinal) || !Lab01CopyLint.CheckText(text).Passed)
                    throw new Exception($"{what}: expected exit 2 and CFD-HARVEST-CASE, got {exit}: {text}");
            }
            async Task Harvested((string Dir, string Key) emitted, params string[] options)
            {
                var (exit, text) = await Run("harvest", emitted.Dir, options);
                if (exit != 0) throw new Exception($"harvest {string.Join(' ', options)} of its own case returned {exit}: {text}");
                using var doc = JsonDocument.Parse(text);
                if (doc.RootElement.GetProperty("runKey").GetString() != emitted.Key) throw new Exception($"harvest {string.Join(' ', options)} changed the run key");
            }

            var gmsh = await Emit("--mesher", "gmsh");
            await Refused("a gmsh case with no --mesher", gmsh.Dir);
            await Harvested(gmsh, "--mesher", "gmsh");
            var bare = await Emit();
            await Harvested(bare);
            await Refused("a structured case as gmsh", bare.Dir, "--mesher", "gmsh");

            // What emit wrote with no --mesher before FR-231: snappyHexMesh with the model's own settings, which no --mesher value names now.
            string old = Path.Combine(root, "old-default");
            using (var session = new AuthoringSession())
            {
                session.Open(Cli.ExampleBytes(), Guid.NewGuid().ToString("D"), true);
                var model = CfdCaseModels.Wing(session, CfdBackendKind.OpenFoamEsi, OperatingPoints.Custom(7.0, 3.0, 0.5),
                    WaterTable.At(OperatingPoints.DefaultTemperatureC, OperatingPoints.SaltSalinityGPerKg));
                foreach (var (rel, content) in OpenFoamCaseEmitter.EmitCaseFiles(model))
                {
                    string full = Path.Combine(old, rel);
                    Directory.CreateDirectory(Path.GetDirectoryName(full)!);
                    await File.WriteAllTextAsync(full, content);
                }
            }
            WriteValidOpenFoamOutputs(old, "840");
            await Refused("a case of the old default with no --mesher", old);
            await Refused("a case of the old default as snappy", old, "--mesher", "snappy");

            // One route, another first cell; and a folder that says nothing about its case.
            await Refused("a structured case of another speed", (await Emit("--speed", "15.433333")).Dir);
            File.Delete(Path.Combine(bare.Dir, "cfdw-manifest.json"));
            await Refused("a folder with no manifest", bare.Dir);
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    /// <summary>
    /// FR-231: the hashes a harvest prints are the ones its folder was emitted with. In every case here the mesh dictionaries of the two cases
    /// are equal, so only the record tells them apart; where no record is left, the mesh files still refuse another mesh and no hash is printed.
    /// </summary>
    private static async Task HarvestIdentityAsync()
    {
        string root = TestTemp.NewDirectory("cfdrun-identity-");
        try
        {
            const string tapered = "docs/proof/fr077-speed-range/tapered.foil";
            async Task<(int Exit, string Text)> Run(string verb, string input, string dir, params string[] options)
            {
                var output = new StringWriter();
                string[] paths = verb == "emit" ? ["--out", dir] : ["--case", dir, "--run-id", Guid.NewGuid().ToString("D")];
                return (await Cli.RunAsync(["cfd-run", verb, input, .. paths, "--json", .. options], output), output.ToString());
            }
            async Task<(string Dir, JsonElement Receipt)> Emit(string input, params string[] options)
            {
                string dir = Path.Combine(root, Guid.NewGuid().ToString("N"));
                var (exit, text) = await Run("emit", input, dir, options);
                if (exit != 0) throw new Exception($"emit {string.Join(' ', options)} returned {exit}: {text}");
                if (options.Contains("su2")) WriteValidSu2Outputs(dir); else WriteValidOpenFoamOutputs(dir, "840");
                using var doc = JsonDocument.Parse(text);
                return (dir, doc.RootElement.Clone());
            }
            var wrong = new List<string>();
            async Task Refused(string what, string names, string dir, string input, params string[] options)
            {
                var (exit, text) = await Run("harvest", input, dir, options);
                using var doc = JsonDocument.Parse(text);
                string answer = doc.RootElement.TryGetProperty("reason", out var reason) ? $"{doc.RootElement.GetProperty("code")}: {reason}" : "a harvest";
                if (exit != 2 || !answer.StartsWith("CFD-HARVEST-CASE", StringComparison.Ordinal) || !answer.Contains(names, StringComparison.Ordinal) || !Lab01CopyLint.CheckText(answer).Passed)
                    wrong.Add($"{what}: expected exit 2 and CFD-HARVEST-CASE naming '{names}', got {exit}: {answer}");
            }
            async Task Printed(string what, string dir, JsonElement? emitted, params string[] options)
            {
                var (exit, text) = await Run("harvest", "example", dir, options);
                if (exit != 0) { wrong.Add($"{what}: harvest returned {exit}: {text}"); return; }
                using var doc = JsonDocument.Parse(text);
                if (options.Contains("su2") && (doc.RootElement.GetProperty("criterionShortfall").GetString()
                    != "convergence not judged · forces compared with nothing · mesh not proven"
                    || doc.RootElement.GetProperty("residualSummary").GetProperty("criterionMet").GetBoolean()))
                    wrong.Add($"{what}: missing SU2 limits or claimed convergence");
                foreach (string hash in new[] { "runKey", "caseModelHash", "meshHash" })
                    if (doc.RootElement.GetProperty(hash).GetString() != emitted?.GetProperty(hash).GetString()) wrong.Add($"{what}: {hash} is {doc.RootElement.GetProperty(hash)}");
                if (!doc.RootElement.TryGetProperty("identity", out var identity) || identity.GetString() != (emitted is null ? "not recorded" : "recorded"))
                    wrong.Add($"{what}: the identity does not say whether it was recorded");
            }

            var (bare, receipt) = await Emit("example");
            // The bytes on disk, not the writer's setting: one line per member, each ended by LF alone on every host.
            byte[] written = await File.ReadAllBytesAsync(Path.Combine(bare, "cfdw-case.json"));
            if (written.Contains((byte)'\r') || written.Count(b => b == (byte)'\n') < 10)
                wrong.Add($"the record's line ends: {written.Count(b => b == (byte)'\r')} CR and {written.Count(b => b == (byte)'\n')} LF bytes, expected no CR and a line per member");
            await Printed("the folder's own case", bare, receipt);
            await Refused("another design", "Different: the design.", bare, tapered);
            await Refused("another angle", "the angle in degrees (3 in the folder, 5 here)", bare, "example", "--alpha", "5");
            await Refused("another water", "the water temperature in C (15 in the folder, 14 here)", bare, "example", "--water-temp", "14");
            await Refused("fresh for salt", "the water salinity in g/kg", bare, "example", "--water", "fresh");
            await Refused("another speed in one first-cell band", "the speed in m/s (7 in the folder, 8 here)", bare, "example", "--speed", "8");
            var (spalding, spaldingReceipt) = await Emit("example", "--experiment", "--wall-treatment", "spalding");
            await Printed("another wall treatment", spalding, spaldingReceipt);
            var (thin, thinReceipt) = await Emit("example", "--experiment", "--first-cell", "1.15um");
            await Printed("another first cell", thin, thinReceipt);

            // A record copied from a sibling with the other wall treatment: every option and mesh file agrees, and only 0/nut tells.
            string resolved = (await Emit("example")).Dir, resolvedNut = Path.Combine(resolved, "0", "nut"), nut = await File.ReadAllTextAsync(resolvedNut);
            string resolvedRecord = await File.ReadAllTextAsync(Path.Combine(resolved, "cfdw-case.json")), spaldingRecord = await File.ReadAllTextAsync(Path.Combine(spalding, "cfdw-case.json"));
            await File.WriteAllTextAsync(Path.Combine(resolved, "cfdw-case.json"), spaldingRecord);
            await Refused("a Spalding record in a wall-resolved folder", "the wall treatment (SpaldingAllYPlus in cfdw-case.json, WallResolved in 0/nut)", resolved, "example");
            await File.WriteAllTextAsync(Path.Combine(spalding, "cfdw-case.json"), resolvedRecord);
            await Refused("a wall-resolved record in a Spalding folder", "the wall treatment (WallResolved in cfdw-case.json, SpaldingAllYPlus in 0/nut)", spalding, "example");
            await File.WriteAllTextAsync(Path.Combine(resolved, "cfdw-case.json"), resolvedRecord);
            foreach (var (what, text) in new[]
            {
                ("a nut field cut short", nut[..nut.IndexOf("    wing", StringComparison.Ordinal)]),
                ("a wall condition this program does not write", nut.Replace("    wing\n    {\n        type            calculated;", "    wing\n    {\n        type            nutkWallFunction;", StringComparison.Ordinal)),
                ("a wall condition in a comment only", nut.Replace("    wing\n    {\n        type            calculated;", "    wing\n    {\n        // type            calculated;", StringComparison.Ordinal)),
                ("a wing patch that stands twice", nut.Replace("    symmetry\n", "    wing\n    {\n        type            nutUSpaldingWallFunction;\n    }\n    symmetry\n", StringComparison.Ordinal)),
                ("a type that stands twice", nut.Replace("    wing\n    {\n", "    wing\n    {\n        type            nutUSpaldingWallFunction;\n", StringComparison.Ordinal))
            })
            {
                if (text == nut) wrong.Add($"{what}: the field was not changed");
                await File.WriteAllTextAsync(resolvedNut, text);
                await Refused(what, "0/nut is missing or different", resolved, "example");
            }
            File.Delete(resolvedNut);
            await Refused("no nut field", "0/nut is missing or different", resolved, "example");
            // The tip cap is a wall too, and the solver reads its condition.
            await File.WriteAllTextAsync(Path.Combine(spalding, "cfdw-case.json"), spaldingRecord);
            string spaldingNut = Path.Combine(spalding, "0", "nut"), whole = await File.ReadAllTextAsync(spaldingNut);
            string mixed = whole.Replace("    tipCap\n    {\n        type            nutUSpaldingWallFunction;", "    tipCap\n    {\n        type            calculated;", StringComparison.Ordinal);
            if (mixed == whole) wrong.Add("the tip cap was not changed");
            await File.WriteAllTextAsync(spaldingNut, mixed);
            await Refused("a tip cap with another wall condition than the wing", "0/nut is missing or different", spalding, "example");
            await File.WriteAllTextAsync(spaldingNut, whole);
            // No record, as in every folder that `cfd-run run` and the app write: the field still decides.
            File.Delete(Path.Combine(spalding, "cfdw-case.json"));
            await Refused("a Spalding folder without a record", "the wall treatment (SpaldingAllYPlus in 0/nut, WallResolved here)", spalding, "example");
            File.Delete(spaldingNut);
            await Refused("no record and no nut field", "0/nut is missing or different", spalding, "example");

            foreach (string mesher in new[] { "gmsh", "cfmesh", "snappy" })
            {
                var (dir, own) = await Emit("example", "--mesher", mesher);
                await Printed(mesher, dir, own, "--mesher", mesher);
                await Refused($"{mesher} at another angle", "the angle", dir, "example", "--mesher", mesher, "--alpha", "5");
                await Refused($"{mesher} as structured", "the mesher (", dir, "example");
            }
            var (su2, su2Receipt) = await Emit("example", "--backend", "su2");
            await Printed("SU2", su2, su2Receipt, "--backend", "su2");
            await Refused("SU2 at another angle", "the angle", su2, "example", "--backend", "su2", "--alpha", "5");
            await Refused("an OpenFOAM folder as SU2", "the backend (OpenFoamEsi in the folder, Su2 here)", bare, "example", "--backend", "su2");
            using (var history = File.OpenWrite(Path.Combine(su2, "history.csv")))
                history.SetLength(16 * 1024 * 1024 + 1);
            foreach (bool recorded in new[] { true, false })
            {
                if (!recorded) File.Delete(Path.Combine(su2, "cfdw-case.json"));
                var (sizeExit, sizeText) = await Run("harvest", "example", su2, "--backend", "su2");
                if (sizeExit != 2 || !sizeText.Contains("CFD-HARVEST-SIZE", StringComparison.Ordinal))
                    wrong.Add($"oversized SU2 history (recorded={recorded}): {sizeExit} {sizeText}");
            }

            // The record of a mesh revision that is gone, and one cut short.
            string record = Path.Combine(bare, "cfdw-case.json");
            string? kept = File.Exists(record) ? await File.ReadAllTextAsync(record) : null;
            if (kept is null) wrong.Add("emit left no record");
            else
            {
                string older = kept.Replace($"\"MesherRevision\": {StructuredWingMesh.Revision}", "\"MesherRevision\": 4", StringComparison.Ordinal);
                await File.WriteAllTextAsync(record, older);
                await Refused("a revision-4 folder", $"the mesher's revision (4 in the folder, {StructuredWingMesh.Revision} here)", bare, "example");
                await File.WriteAllTextAsync(record, kept.Replace(receipt.GetProperty("caseModelHash").GetString()!, new string('0', 64), StringComparison.Ordinal));
                await Refused("a case this version writes otherwise", "a setting that this program version writes differently", bare, "example");
                await File.WriteAllTextAsync(record, kept[..(kept.Length / 2)]);
                await Refused("a record cut short", "cfdw-case.json", bare, "example");
                File.Delete(record);
            }

            // No record: the mesh files decide, and no hash is printed. Each folder differs from the options in one file.
            await Printed("no record", bare, null);
            foreach (var (mesher, file) in new[] { ("structured", StructuredCase.DictPath), ("gmsh", GmshCase.GeoPath), ("cfmesh", OpenFoamCaseEmitter.CfMeshDictPath), ("snappy", "system/snappyHexMeshDict"), ("structured", "cfdw-manifest.json") })
            {
                var (dir, _) = await Emit("example", "--mesher", mesher);
                File.Delete(Path.Combine(dir, "cfdw-case.json"));
                await File.AppendAllTextAsync(Path.Combine(dir, file), " ");
                await Refused($"{mesher} with another {file}", file, dir, "example", "--mesher", mesher);
            }
            await Refused("a folder that does not exist", "does not exist", Path.Combine(root, "absent"), "example");
            await Refused("an SU2 folder that does not exist", "does not exist", Path.Combine(root, "absent"), "example", "--backend", "su2");
            string empty = (await Emit("example")).Dir;
            Directory.Delete(Path.Combine(empty, "postProcessing"), recursive: true);
            var (noOutputs, noOutputsText) = await Run("harvest", "example", empty);
            if (noOutputs == 0 || !noOutputsText.Contains("CFD-NO-OUTPUTS", StringComparison.Ordinal)) wrong.Add($"missing outputs: {noOutputs}: {noOutputsText}");
            if (wrong.Count > 0) throw new Exception(string.Join(" || ", wrong));
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    private static void WriteValidSu2Outputs(string caseDir)
    {
        var history = new StringBuilder("\"Inner_Iter\",\"rms[P]\",\"CL\",\"CD\",\"CMy\"\n");
        for (int i = 1; i <= 250; i++) history.Append(CultureInfo.InvariantCulture, $"{i},{-3 - i * 0.02:R},0.19,0.0134,-0.05\n");
        File.WriteAllText(Path.Combine(caseDir, "history.csv"), history.ToString());
    }

    private static async Task FirstCellOverrideAsync()
    {
        string root = TestTemp.NewDirectory("cfdrun-first-cell-");
        try
        {
            // FR-133 uses the checked FR-077 example point. Build its unchanged default independently of the CLI.
            using var session = new AuthoringSession();
            session.Open(Cli.ExampleBytes(), Guid.NewGuid().ToString("D"), true);
            var baseline = CfdCaseModels.WingRun(session, OperatingPoints.Custom(15.433333, 3, 0.5),
                WaterTable.At(15, OperatingPoints.SaltSalinityGPerKg));
            string[] point = ["--speed", "15.433333", "--alpha", "3", "--water", "salt", "--water-temp", "15", "--json"];

            async Task<(string Key, string Mesh, string Model)> CheckCase(string verb, string mesher, double height, params string[] options)
            {
                var output = new StringWriter();
                string dir = Path.Combine(root, Guid.NewGuid().ToString("N"));
                string[] paths = verb == "emit" ? ["--out", dir]
                    : ["--out", Path.Combine(root, "run.cfdw.json"), "--runs", dir, "--distro", "cfdw-nosuch-distro-test"];
                int exit = await Cli.RunAsync(["cfd-run", verb, "example", "--mesher", mesher, .. point, .. paths, .. options], output);
                // The harness refuses the solver after staging.
                if (exit != (verb == "emit" ? 0 : 6)) throw new Exception($"{verb} {string.Join(' ', options)} returned {exit}: {output}");
                using var doc = JsonDocument.Parse(output.ToString());
                var receipt = doc.RootElement;
                string key = receipt.GetProperty("runKey").GetString()!;
                string mesh = receipt.GetProperty("meshHash").GetString()!;
                string model = receipt.GetProperty("caseModelHash").GetString()!;
                string caseDir = verb == "emit" ? dir : Path.Combine(dir, "runs", key);
                if (receipt.GetProperty("firstLayerHeightMeters").GetDouble() != height)
                    throw new Exception($"{verb} expected {height:R} m in receipt: {output}");
                if (options.Contains("h3") && receipt.GetProperty("experimentLabel").GetString() != "h3")
                    throw new Exception("Missing experiment label");
                if (mesher == "structured")
                {
                    var dict = StructuredCase.ParseDict(await File.ReadAllTextAsync(Path.Combine(caseDir, StructuredCase.DictPath)));
                    if (dict.FirstLayerHeightMeters != height) throw new Exception($"Expected {height:R} m in structuredMeshDict");
                }
                else
                {
                    string dict = await File.ReadAllTextAsync(Path.Combine(caseDir, "system", "snappyHexMeshDict"));
                    if (!dict.Contains(FormattableString.Invariant($"firstLayerThickness {2 * height:G17};"), StringComparison.Ordinal))
                        throw new Exception($"Expected a first layer twice the centre distance {height:R} m");
                }
                return (key, mesh, model);
            }

            var original = await CheckCase("emit", "structured", 1.25e-6);
            if (original != (baseline.ComputeCaseKey(), baseline.ComputeMeshHash(), baseline.ComputeCaseModelHash()))
                throw new Exception("Omitting --first-cell changed the default hashes");
            var thin = await CheckCase("emit", "structured", 1.15e-6, "--experiment", "h3", "--first-cell", "1.15um");
            if (thin.Key == original.Key || thin.Mesh == original.Mesh || thin.Model == original.Model)
                throw new Exception("Changing first-cell height must change all three hashes");
            foreach (string value in new[] { "1.15e-6", "0.00000115", "1.15e-6m", "1.15µm" })
                if (await CheckCase("emit", "structured", 1.15e-6, "--first-cell", value, "--experiment") != thin)
                    throw new Exception($"Equivalent height {value} changed the hashes");
            await CheckCase("emit", "structured", 0.5e-6, "--experiment", "--first-cell", "0.5um");
            await CheckCase("emit", "structured", 1e-4, "--experiment", "--first-cell", "100um");

            // An external mesher stops at the harness guard without building another full wing mesh in-process.
            var emitted = await CheckCase("emit", "snappy", 8e-7, "--experiment", "--first-cell", "8e-7m");
            if (await CheckCase("run", "snappy", 8e-7, "--beyond-checked-limit", "--first-cell", "0.8um") != emitted)
                throw new Exception("Run staged a different case from emit");
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    private static async Task WallTreatmentOverrideAsync()
    {
        string tempRoot = TestTemp.NewDirectory("cfdrun-spalding-cli-");
        try
        {
            // 1. R1 point (example, 25 kn = 12.861111 m/s, 25 C salt, 3 deg, structured) emits WallResolved by default (#92).
            string r1Dir = Path.Combine(tempRoot, "r1-wr");
            var output = new StringWriter();
            int exit = await Cli.RunAsync(["cfd-run", "emit", "example", "--backend", "openfoam", "--mesher", "structured",
                "--speed", "12.861111", "--alpha", "3", "--water", "salt", "--water-temp", "25", "--out", r1Dir, "--json"], output);
            if (exit != 0) throw new Exception($"R1 default emit returned {exit}: {output}");
            string r1Key, r1Mesh;
            using (var doc = JsonDocument.Parse(output.ToString()))
            {
                r1Key = doc.RootElement.GetProperty("runKey").GetString()!;
                r1Mesh = doc.RootElement.GetProperty("meshHash").GetString()!;
            }
            string r1Nut = await File.ReadAllTextAsync(Path.Combine(r1Dir, "0", "nut"));
            if (r1Nut.Contains("nutUSpaldingWallFunction", StringComparison.Ordinal))
                throw new Exception("R1 default emit unexpectedly wrote nutUSpaldingWallFunction");

            // 2. Forcing --wall-treatment spalding at R1 WITHOUT --beyond-checked-limit or --experiment fails closed (exit 2).
            string badDir = Path.Combine(tempRoot, "r1-unflagged");
            output.GetStringBuilder().Clear();
            exit = await Cli.RunAsync(["cfd-run", "emit", "example", "--backend", "openfoam", "--mesher", "structured",
                "--speed", "12.861111", "--alpha", "3", "--water", "salt", "--water-temp", "25",
                "--wall-treatment", "spalding", "--out", badDir, "--json"], output);
            if (exit != 2 || !output.ToString().Contains("CFD-WALL-TREATMENT-OVERRIDE", StringComparison.Ordinal))
                throw new Exception($"expected exit 2 CFD-WALL-TREATMENT-OVERRIDE without flag, got {exit}: {output}");

            // 3. R1_spalding with --beyond-checked-limit --wall-treatment spalding emits nutUSpaldingWallFunction on wing + tipCap,
            // keeps identical meshHash, and gets a disjoint runKey!
            string r1SpDir = Path.Combine(tempRoot, "r1-spalding");
            output.GetStringBuilder().Clear();
            exit = await Cli.RunAsync(["cfd-run", "emit", "example", "--backend", "openfoam", "--mesher", "structured",
                "--speed", "12.861111", "--alpha", "3", "--water", "salt", "--water-temp", "25",
                "--beyond-checked-limit", "--wall-treatment", "spalding", "--out", r1SpDir, "--json"], output);
            if (exit != 0) throw new Exception($"R1_spalding emit returned {exit}: {output}");
            string r1SpKey, r1SpMesh;
            using (var doc = JsonDocument.Parse(output.ToString()))
            {
                r1SpKey = doc.RootElement.GetProperty("runKey").GetString()!;
                r1SpMesh = doc.RootElement.GetProperty("meshHash").GetString()!;
            }
            if (r1SpMesh != r1Mesh) throw new Exception($"R1_spalding meshHash {r1SpMesh} != R1 meshHash {r1Mesh}");
            if (r1SpKey == r1Key) throw new Exception("R1_spalding runKey must differ from R1 WallResolved runKey");
            string r1SpNut = await File.ReadAllTextAsync(Path.Combine(r1SpDir, "0", "nut"));
            if (!r1SpNut.Contains("nutUSpaldingWallFunction;", StringComparison.Ordinal) || !r1SpNut.Contains("tipCap", StringComparison.Ordinal))
                throw new Exception("R1_spalding 0/nut missing wing/tipCap nutUSpaldingWallFunction");

            // 4. `cfd-run run` with --beyond-checked-limit --wall-treatment spalding stages R1_spalding with exact matching runKey!
            string runsDir = Path.Combine(tempRoot, "runs"), outProj = Path.Combine(tempRoot, "r1sp.cfdw.json");
            output.GetStringBuilder().Clear();
            exit = await Cli.RunAsync(["cfd-run", "run", "example", "--out", outProj, "--runs", runsDir,   // no --mesher: the default is the structured route (FR-231)
                "--speed", "12.861111", "--alpha", "3", "--water", "salt", "--water-temp", "25",
                "--distro", "cfdw-nosuch-distro-test", "--beyond-checked-limit", "--wall-treatment", "spalding", "--json"], output);
            using (var runDoc = JsonDocument.Parse(output.ToString()))
            {
                string stagedKey = runDoc.RootElement.GetProperty("runKey").GetString()!;
                if (stagedKey != r1SpKey) throw new Exception($"cfd-run run R1_spalding runKey {stagedKey} != emit runKey {r1SpKey}");
            }
            string stagedNut = await File.ReadAllTextAsync(Path.Combine(runsDir, "runs", r1SpKey, "0", "nut"));
            if (!stagedNut.Contains("nutUSpaldingWallFunction;", StringComparison.Ordinal))
                throw new Exception("cfd-run run R1_spalding did not stage nutUSpaldingWallFunction in 0/nut");

            // 5. `cfd-run run` at t245_a10 (25 kn = 12.861111 m/s, 24.5 C fresh, +10 deg, --beyond-checked-limit)
            // automatically selects 1.15 um + SpaldingAllYPlus (EffectiveRevision = 4) without needing --wall-treatment!
            string t245Proj = Path.Combine(tempRoot, "t245.cfdw.json");
            output.GetStringBuilder().Clear();
            // No process may start in this harness, so nothing says that the first run is over, and a second start beside it is refused by name (FR-212, Ruling 416 D1).
            int beside = await Cli.RunAsync(["cfd-run", "run", "example", "--out", t245Proj, "--runs", runsDir, "--section", "root", "--distro", "cfdw-nosuch-distro-test", "--json"], output);
            string refusal = output.ToString();
            if (beside == 0 || !refusal.Contains("CFD-SOLVE-BUSY", StringComparison.Ordinal) || !refusal.Contains("was not confirmed", StringComparison.Ordinal) || Directory.GetDirectories(Path.Combine(runsDir, "runs")).Length != 1)
                throw new Exception($"a second start beside a run whose end is not confirmed returned {beside}: {refusal}");
            output.GetStringBuilder().Clear();
            // The next case is about its files, so it has a folder of its own.
            await Cli.RunAsync(["cfd-run", "run", "example", "--out", t245Proj, "--runs", runsDir + "-2", "--mesher", "structured",
                "--speed", "12.861111", "--alpha", "10", "--water", "fresh", "--water-temp", "24.5",
                "--distro", "cfdw-nosuch-distro-test", "--beyond-checked-limit", "--json"], output);
            string t245Key;
            using (var t245Doc = JsonDocument.Parse(output.ToString()))
                t245Key = t245Doc.RootElement.GetProperty("runKey").GetString()!;
            string t245Nut = await File.ReadAllTextAsync(Path.Combine(runsDir + "-2", "runs", t245Key, "0", "nut"));
            string t245MeshDict = await File.ReadAllTextAsync(Path.Combine(runsDir + "-2", "runs", t245Key, "system", "structuredMeshDict"));
            if (!t245Nut.Contains("nutUSpaldingWallFunction;", StringComparison.Ordinal))
                throw new Exception("t245_a10 did not automatically select SpaldingAllYPlus");
            if (!t245MeshDict.Contains("1.15E-06", StringComparison.OrdinalIgnoreCase))
                throw new Exception("t245_a10 did not cap firstLayerHeight at 1.15 um: " + t245MeshDict);
        }
        finally
        {
            if (Directory.Exists(tempRoot)) Directory.Delete(tempRoot, recursive: true);
        }
    }

    /// <summary>FR-365: cfd-run emit uses OperatingPoints.ResolveProjectWater (brief before goals, then defaults, preserving brackish salinity and flag overrides).</summary>
    private static async Task ProjectWaterMatchesSingleRuleAsync()
    {
        string tempRoot = TestTemp.NewDirectory("cfdrun-water-rule-");
        try
        {
            static string SourceName(WaterFieldSource s) => s switch
            {
                WaterFieldSource.Typed => "flag",
                WaterFieldSource.Project => "project",
                _ => "default"
            };

            async Task CheckCaseAsync(string name, string projectPath, double? flagTempC, bool? flagFresh)
            {
                using var session = await Cli.OpenAsync(projectPath, CancellationToken.None);
                var expected = OperatingPoints.ResolveProjectWater(
                    session,
                    temperatureOverrideC: flagTempC,
                    salinityOverrideGPerKg: flagFresh is { } fresh ? (fresh ? 0.0 : OperatingPoints.SaltSalinityGPerKg) : null);

                var args = new List<string> { "cfd-run", "emit", projectPath, "--backend", "openfoam", "--out", Path.Combine(tempRoot, name), "--speed", "7", "--json" };
                if (flagFresh is { } f) { args.Add("--water"); args.Add(f ? "fresh" : "salt"); }
                if (flagTempC is { } t) { args.Add("--water-temp"); args.Add(t.ToString(CultureInfo.InvariantCulture)); }

                var output = new StringWriter();
                int exit = await Cli.RunAsync([.. args], output);
                if (exit != 0) throw new Exception($"{name}: emit exited {exit}: {output}");
                using var doc = JsonDocument.Parse(output.ToString());
                var root = doc.RootElement;
                var emitted = root.GetProperty("water").Deserialize<WaterRecord>(JsonSerializerOptions.Web)
                    ?? throw new Exception($"{name}: emit had no water");
                string? salSrc = root.GetProperty("salinitySource").GetString();
                string? tempSrc = root.GetProperty("temperatureSource").GetString();
                if (emitted != expected.Water || salSrc != SourceName(expected.SalinitySource) || tempSrc != SourceName(expected.TemperatureSource))
                    throw new Exception($"{name}: emit=({emitted}, {salSrc}, {tempSrc}) != rule=({expected.Water}, {expected.SalinitySource}, {expected.TemperatureSource})");
            }

            string defaultPath = Path.Combine(tempRoot, "default.cfdw.json");
            using (var s = new AuthoringSession())
            {
                s.Open(Cli.ExampleBytes(), Guid.NewGuid().ToString("D"), false);
                await File.WriteAllBytesAsync(defaultPath, s.SaveImage());
            }

            string brackishPath = Path.Combine(tempRoot, "brackish.cfdw.json");
            using (var s = new AuthoringSession())
            {
                s.Open(Cli.ExampleBytes(), Guid.NewGuid().ToString("D"), false);
                s.Seed(new SetupSeedRequest(
                    Purpose: DisciplinePresets.All[0].Id,
                    Water: WaterTable.At(22, 18.0),
                    AcknowledgeAllFlagged: true), Guid.NewGuid().ToString("D"));
                await File.WriteAllBytesAsync(brackishPath, s.SaveImage());
            }

            string briefOverGoalPath = Path.Combine(tempRoot, "brief-over-goal.cfdw.json");
            using (var s = new AuthoringSession())
            {
                s.Open(Cli.ExampleBytes(), Guid.NewGuid().ToString("D"), false);
                s.Seed(new SetupSeedRequest(
                    Purpose: DisciplinePresets.All[0].Id,
                    Water: WaterTable.At(22, 18.0),
                    AcknowledgeAllFlagged: true), Guid.NewGuid().ToString("D"));
                var brief = CfdWorkbench.Core.Studio.StudioBriefExtractor.ExtractFromPlainText("90 kg rider in fresh water at 20 °C").Document;
                s.RecordStudioSession(CfdWorkbench.Core.Studio.StudioRecords.FinalizeSession(new CfdWorkbench.Core.Studio.StudioSessionRecord(
                    Guid.NewGuid().ToString("D"), "FR-365", DateTimeOffset.UtcNow,
                    [CfdWorkbench.Core.Studio.StudioRecords.CreateFoilReqVersion(brief, "v1")], [], [], [], "")));
                await File.WriteAllBytesAsync(briefOverGoalPath, s.SaveImage());
            }

            await CheckCaseAsync("default", defaultPath, null, null);
            await CheckCaseAsync("brackish-goal", brackishPath, null, null);
            await CheckCaseAsync("brackish-flag-temp", brackishPath, 19.0, null);
            await CheckCaseAsync("brackish-flag-kind", brackishPath, null, true);
            await CheckCaseAsync("brief-over-goal", briefOverGoalPath, null, null);
            await CheckCaseAsync("brief-flag-both", briefOverGoalPath, 24.0, false);
        }
        finally
        {
            if (Directory.Exists(tempRoot)) Directory.Delete(tempRoot, recursive: true);
        }
    }

    private static void WriteValidOpenFoamOutputs(string caseDir, string timeDir)
    {
        string tPath = Path.Combine(caseDir, timeDir);
        Directory.CreateDirectory(tPath);
        foreach (string field in new[] { "U", "p", "nuTilda" })
            File.WriteAllText(Path.Combine(tPath, field), $"FoamFile\n{{\n    version 2.0;\n    format ascii;\n    class volScalarField;\n    object {field};\n}}\ninternalField uniform 0;\n\n{CfdWorkbench.Tests.Shared.CfdRunFakes.FoamFooter}\n", Encoding.UTF8);

        string fcDir = Path.Combine(caseDir, "postProcessing", "forceCoeffs", "0");
        Directory.CreateDirectory(fcDir);
        var fc = new StringBuilder("# Force coefficients\n# Time\tCd\tCs\tCl\tCmRoll\tCmPitch\tCmYaw\n");
        for (int i = 1; i <= 840; i++)   // the drift check reads four 200-iteration windows
        {
            double cl = 0.412 + (i % 2 == 0 ? 1e-4 : -1e-4);
            double cd = 0.0184 + (i % 2 == 0 ? 2e-5 : -2e-5);
            fc.AppendLine(string.Create(CultureInfo.InvariantCulture, $"{i}\t{cd:G17}\t0\t{cl:G17}\t0\t-0.041\t0"));
        }
        File.WriteAllText(Path.Combine(fcDir, "coefficient.dat"), fc.ToString(), Encoding.UTF8);

        string siDir = Path.Combine(caseDir, "postProcessing", "solverInfo", "0");
        Directory.CreateDirectory(siDir);
        File.WriteAllText(Path.Combine(siDir, "solverInfo.dat"),
            "# Solver info\n# Time\tU_solver\tUx_initial\tUx_final\tUx_iters\tU_converged\tp_solver\tp_initial\tp_final\tp_iters\tp_converged\tnuTilda_solver\tnuTilda_initial\tnuTilda_final\tnuTilda_iters\tnuTilda_converged\n" +
            "1\tsmoothSolver\t0.8\t0.4\t5\tfalse\tGAMG\t0.5\t0.2\t10\tfalse\tsmoothSolver\t0.2\t0.1\t5\tfalse\n" +
            "840\tsmoothSolver\t2e-4\t1e-4\t2\ttrue\tGAMG\t2e-4\t1e-4\t3\ttrue\tsmoothSolver\t4e-5\t2e-5\t2\ttrue\n", Encoding.UTF8);

        string ypDir = Path.Combine(caseDir, "postProcessing", "yPlus", "0");
        Directory.CreateDirectory(ypDir);
        File.WriteAllText(Path.Combine(ypDir, "yPlus.dat"), "# yPlus\n# Time\tpatch\tmin\tmax\taverage\tp95\n840\twing\t0.12\t1.38\t0.45\t0.62\n", Encoding.UTF8);

        string wssDir = Path.Combine(caseDir, "postProcessing", "wallShearStress", "0");
        Directory.CreateDirectory(wssDir);
        File.WriteAllText(Path.Combine(wssDir, "wallShearStress.dat"), "# wss\n# Time\tpatch\tmin\tmax\tintegral\n840\twing\t(-5 0 0)\t(20 0 0)\t(1.2 0 0)\n", Encoding.UTF8);

        string surfDir = Path.Combine(caseDir, "postProcessing", "wingSurface", timeDir);
        Directory.CreateDirectory(surfDir);
        File.WriteAllText(Path.Combine(surfDir, "wing.raw"), "# x y z p Cp wallShearStress\n0.01 0.1 0.005 -1200.0 -1.84 14.2\n0.05 0.2 0.002 650.0 1.00 8.5\n", Encoding.UTF8);
    }
}
