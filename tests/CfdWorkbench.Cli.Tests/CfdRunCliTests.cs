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
    public static async Task<int> RunAsync(string[]? only = null)
    {
        int matched = 0;
        int failures = 0;
        async Task<int> Check(string name, Func<Task> body)
        {
            if (only is { Length: > 0 } && !only.Any(p => name.StartsWith(p, StringComparison.Ordinal))) return 0;
            matched++;
            return await RunCheckAsync(name, body);
        }

        failures += await Check("Cli_CfdRun_EmitStatusHarvest_ParityWithCore", EmitStatusHarvest_ParityWithCoreAsync);
        failures += await Check("Cli_CfdRun_WallTreatmentOverride_R1DefaultPreserved_And_SpaldingOptIn", WallTreatmentOverrideAsync);
        failures += await Check("Cli_CfdRun_FirstCell_RefusesUnflaggedAndInvalid", FirstCellRefusalsAsync);
        failures += await Check("Cli_CfdRun_NoMesherFlag_UsesStructuredRoute", NoMesherFlagAsync);
        failures += await Check("Cli_CfdRun_Interrupted_ListsAndRefusesWithoutAScan", InterruptedAsync);
        failures += await Check("Cli_CfdRun_EmitSu2Section_RefusedAndWritesNothing", EmitSu2SectionAsync);
        failures += await Check("Cli_CfdRun_EmitIntoAFolderWithResults_RefusedAndWritesNothing", EmitIntoResultsAsync);
        failures += await Check("Cli_CfdRun_Harvest_ReadsTheLogOfTheParallelSolve", HarvestParallelLogAsync);
        failures += await Check("Cli_CfdRun_Harvest_RefusesACaseOfAnotherMesher", HarvestOfAnotherCaseAsync);
        failures += await Check("Cli_CfdRun_Harvest_TakesTheIdentityFromTheFoldersRecord", HarvestIdentityAsync);
        failures += await Check("Cli_CfdRun_FirstCell_30Kn_EmittedAndStagedKeys", FirstCellOverrideAsync);
        failures += await Check("Cli_CfdRun_UnknownMesher_StatesSentenceAndListOfNames", UnknownMesherRefusedAsync);
        failures += await Check("Cli_CfdRun_WingMesher_RequiresExperimentAndWarns", WingMesherExperimentGuardAsync);
        failures += await Check("Cli_CfdRun_Su2UnsupportedMesher_RefusedBeforeWrite", Su2UnsupportedMesherRefusedAsync);
        failures += await Check("Cli_CfdRun_CaseRecord_PinsHonouredRouteAsLabelOnly", CaseRecordPinsRouteLabelOnlyAsync);
        failures += await Check("Cli_CfdRun_OldCasesAndRecordsWithoutRoute_OpenAsBefore", OldCasesWithoutRouteOpenAsBeforeAsync);
        failures += await Check("Cli_CfdRun_LegacySu2Status", LegacySu2StatusAsync);
        failures += await Check("Cli_CfdRun_ProjectWater_MatchesSingleRule_BriefGoalBrackishAndFlags", ProjectWaterMatchesSingleRuleAsync);
        if (only is { Length: > 0 } && matched == 0)
        {
            Console.WriteLine("FAIL SELECTOR " + string.Join(',', only) + " matched no check");
            failures++;
        }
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
            foreach (string[] asked in new string[][] { [], ["--experiment"], ["--backend", "su2"], ["--beyond-checked-limit"] })
            {
                string folder = Path.Combine(Path.GetTempPath(), "cfdrun-closing-" + Guid.NewGuid().ToString("N"));
                await Refused("CFD-MESHER-UNKNOWN", ["--mesher", "closing-tip", "--out", folder, "--runs", folder + "-runs", .. asked]);
                if (Directory.Exists(folder) || Directory.Exists(folder + "-runs") || File.Exists(folder)) throw new Exception($"{verb} {string.Join(' ', asked)} wrote something");
            }
            if (CfdRunVerb.Usage.Contains("closing", StringComparison.OrdinalIgnoreCase)) throw new Exception("the usage names a mesher that nobody may choose");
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
                string[] harvestOptions = options.Where(o => o != "--experiment").ToArray();
                int exit = await Cli.RunAsync(["cfd-run", "harvest", "example", "--case", dir, "--run-id", Guid.NewGuid().ToString("D"), "--json", .. harvestOptions], output);
                using var doc = JsonDocument.Parse(output.ToString());
                if (exit != 0 || doc.RootElement.GetProperty("state").GetString() != (met ? "Completed" : "CompletedResidualNotMet")) throw new Exception($"{what} returned {exit}: {output}");
            }
            await Harvest("a wing with its parallel log", true, [], ("log.mpirun", whole));
            await Harvest("a wing whose parallel log was cut", false, [], ("log.mpirun", cut), ("log.simpleFoam", whole));
            await Harvest("a wing solved by hand", true, [], ("log.simpleFoam", whole));
            await Harvest("a serial case beside a parallel log", false, ["--experiment", "--mesher", "gmsh"], ("log.mpirun", whole));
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
            if (bare.Key == (await Emit("--experiment", "--mesher", "gmsh")).Key) throw new Exception("--mesher gmsh no longer selects gmsh");

            // run: a grid study belongs to the structured route, so it is refused on another one, before the speed is looked at.
            var study = await Run("run", "--refine", "1.15", "--speed", "40");
            if (!study.Text.Contains("CFD-SETUP-SPEED", StringComparison.Ordinal)) throw new Exception($"run with no --mesher is not on the structured route: {study.Text}");

            // A section case has its own mesher, and SU2 shares the wing's structured mesh while keeping its own backend key.
            using var session = new AuthoringSession();
            session.Open(Cli.ExampleBytes(), Guid.NewGuid().ToString("D"), true);
            var (op, water) = (OperatingPoints.Custom(7.0, 3.0, 0.5), WaterTable.At(OperatingPoints.DefaultTemperatureC, OperatingPoints.SaltSalinityGPerKg));
            if ((await Emit("--section", "root")).Mesh != CfdCaseModels.Section(session, 0, op, water).ComputeMeshHash()) throw new Exception("--section changed its case");
            if ((await Emit("--backend", "su2")).Mesh != CfdCaseModels.WingRun(session, op, water, backend: CfdBackendKind.Su2).ComputeMeshHash()
                || (await Emit("--backend", "su2")).Mesh != bare.Mesh) throw new Exception("--backend su2 is not on the structured wing mesh");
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

            var gmsh = await Emit("--experiment", "--mesher", "gmsh");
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
                var (dir, own) = await Emit("example", "--experiment", "--mesher", mesher);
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
                var (dir, _) = await Emit("example", "--experiment", "--mesher", mesher);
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
            if (await CheckCase("run", "snappy", 8e-7, "--experiment", "--beyond-checked-limit", "--first-cell", "0.8um") != emitted)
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

    /// <summary>W9 M3 slice 1 (Row 1): an unknown --mesher name gets a sentence and the list of names in emit, run and harvest.</summary>
    private static async Task UnknownMesherRefusedAsync()
    {
        string root = TestTemp.NewDirectory("cfdrun-unknown-mesher-");
        try
        {
            foreach (string sub in new[] { "emit", "run", "harvest" })
            {
                var badSw = new StringWriter();
                string[] subArgs = sub switch
                {
                    "emit" => ["--out", Path.Combine(root, "bad-emit")],
                    "run" => ["--out", Path.Combine(root, "bad-run.cfdw.json"), "--runs", Path.Combine(root, "bad-runs")],
                    _ => ["--case", Path.Combine(root, "bad-case"), "--run-id", Guid.NewGuid().ToString("D")],
                };
                int badExit = await Cli.RunAsync(["cfd-run", sub, "example", "--mesher", "octree", .. subArgs, "--json"], badSw);
                if (badExit != 2) throw new Exception($"{sub} --mesher octree expected 2, got {badExit}: {badSw}");
                using var badDoc = JsonDocument.Parse(badSw.ToString());
                string? badCode = badDoc.RootElement.GetProperty("code").GetString();
                string? badReason = badDoc.RootElement.TryGetProperty("reason", out var br) ? br.GetString() : null;
                string? badWhy = null;
                if (badCode != "CFD-MESHER-UNKNOWN" || string.IsNullOrWhiteSpace(badReason)
                    || !badReason.Contains("octree", StringComparison.Ordinal)
                    || !badReason.Contains("structured", StringComparison.Ordinal)
                    || !badReason.Contains("gmsh", StringComparison.Ordinal)
                    || !badReason.Contains("cfmesh", StringComparison.Ordinal)
                    || !badReason.Contains("snappy", StringComparison.Ordinal)
                    || !CfdWorkbench.Core.Studio.StudioNarrativeBuilder.IsCopyClean(badReason, out badWhy))
                    throw new Exception($"{sub} --mesher octree expected sentence + list of names ({badWhy}): {badSw}");
            }
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, recursive: true); }
    }

    /// <summary>W9 M3 slice 1 (1, Row 2 &amp; Row 3): OpenFOAM + structured is default; Gmsh, cfMesh and snappy for a wing are refused before write unless --experiment, and then warn with only what is known and stage their route.</summary>
    private static async Task WingMesherExperimentGuardAsync()
    {
        string root = TestTemp.NewDirectory("cfdrun-wing-exp-");
        try
        {
            // Default with neither --backend nor --mesher is OpenFOAM on the structured wing mesh, with no experiment warning.
            string defaultDir = Path.Combine(root, "default-of");
            var outWriter = new StringWriter();
            int defExit = await Cli.RunAsync(["cfd-run", "emit", "example", "--out", defaultDir, "--json"], outWriter);
            if (defExit != 0) throw new Exception($"default emit failed ({defExit}): {outWriter}");
            using (var defDoc = JsonDocument.Parse(outWriter.ToString()))
            {
                if (defDoc.RootElement.GetProperty("backend").GetString() != "openfoam-esi")
                    throw new Exception("OpenFOAM must stay the default solver");
                if (!File.Exists(Path.Combine(defaultDir, StructuredCase.DictPath)))
                    throw new Exception("Structured mesher must stay the default wing mesh");
                if (defDoc.RootElement.TryGetProperty("warning", out var w) && w.ValueKind != JsonValueKind.Null)
                    throw new Exception($"default structured emit should not warn: {w}");
            }

            foreach (string mesher in new[] { "gmsh", "cfmesh", "snappy" })
            {
                // 1. emit without --experiment (and with --beyond-checked-limit alone) is refused before anything is written.
                foreach (string[] extra in (string[][])[[], ["--beyond-checked-limit"]])
                {
                    string refusedEmitDir = Path.Combine(root, $"refused-emit-{mesher}-{extra.Length}");
                    var sw = new StringWriter();
                    int exit = await Cli.RunAsync(["cfd-run", "emit", "example", "--mesher", mesher, "--out", refusedEmitDir, "--json", .. extra], sw);
                    if (exit != 2) throw new Exception($"emit --mesher {mesher} without --experiment returned {exit}: {sw}");
                    if (Directory.Exists(refusedEmitDir)) throw new Exception($"refused emit --mesher {mesher} created {refusedEmitDir}");
                    using var doc = JsonDocument.Parse(sw.ToString());
                    string? code = doc.RootElement.GetProperty("code").GetString();
                    string? reason = doc.RootElement.GetProperty("reason").GetString();
                    string? why = null;
                    if (code != "CFD-MESHER-EXPERIMENT" || string.IsNullOrWhiteSpace(reason)
                        || !reason.Contains("structured", StringComparison.OrdinalIgnoreCase)
                        || !reason.Contains("--experiment", StringComparison.Ordinal)
                        || !CfdWorkbench.Core.Studio.StudioNarrativeBuilder.IsCopyClean(reason, out why))
                        throw new Exception($"emit --mesher {mesher} bad refusal ({why}): {sw}");
                }

                // 2. run without --experiment (and with --beyond-checked-limit alone) is refused before anything is written.
                foreach (string[] extra in (string[][])[[], ["--beyond-checked-limit"]])
                {
                    string refusedRuns = Path.Combine(root, $"refused-runs-{mesher}-{extra.Length}");
                    string refusedOut = Path.Combine(root, $"refused-out-{mesher}-{extra.Length}.cfdw.json");
                    var sw = new StringWriter();
                    int exit = await Cli.RunAsync(["cfd-run", "run", "example", "--mesher", mesher, "--out", refusedOut, "--runs", refusedRuns,
                        "--distro", "cfdw-nosuch-distro-test", "--json", .. extra], sw);
                    if (exit != 2) throw new Exception($"run --mesher {mesher} without --experiment returned {exit}: {sw}");
                    if (Directory.Exists(refusedRuns) || File.Exists(refusedOut))
                        throw new Exception($"refused run --mesher {mesher} wrote files");
                    using var doc = JsonDocument.Parse(sw.ToString());
                    if (doc.RootElement.GetProperty("code").GetString() != "CFD-MESHER-EXPERIMENT")
                        throw new Exception($"run --mesher {mesher} expected CFD-MESHER-EXPERIMENT: {sw}");
                }

                // 3. With --experiment, emit and run proceed, say only what is known ("This mesher has not passed the mesh checks on a wing"), and prove which route staged.
                string expEmitDir = Path.Combine(root, $"exp-emit-{mesher}");
                var emitOut = new StringWriter();
                int expEmitExit = await Cli.RunAsync(["cfd-run", "emit", "example", "--experiment", "--mesher", mesher, "--out", expEmitDir, "--json"], emitOut);
                if (expEmitExit != 0) throw new Exception($"emit --experiment --mesher {mesher} returned {expEmitExit}: {emitOut}");
                using (var doc = JsonDocument.Parse(emitOut.ToString()))
                {
                    string? warn = doc.RootElement.TryGetProperty("warning", out var w) ? w.GetString() : null;
                    string? why = null;
                    if (string.IsNullOrWhiteSpace(warn)
                        || !warn.Contains("This mesher has not passed the mesh checks on a wing", StringComparison.Ordinal)
                        || warn.Contains("its mesh did not pass", StringComparison.Ordinal)
                        || !CfdWorkbench.Core.Studio.StudioNarrativeBuilder.IsCopyClean(warn, out why))
                        throw new Exception($"emit --experiment --mesher {mesher} missing or inaccurate warning ({why}): {emitOut}");
                }

                string expRuns = Path.Combine(root, $"exp-runs-{mesher}");
                string expOut = Path.Combine(root, $"exp-out-{mesher}.cfdw.json");
                var runOut = new StringWriter();
                int expRunExit = await Cli.RunAsync(["cfd-run", "run", "example", "--experiment", "--mesher", mesher, "--out", expOut, "--runs", expRuns,
                    "--distro", "cfdw-nosuch-distro-test", "--json"], runOut);
                if (expRunExit != 6) throw new Exception($"run --experiment --mesher {mesher} expected post-stage harness stop 6, got {expRunExit}: {runOut}");
                using (var doc = JsonDocument.Parse(runOut.ToString()))
                {
                    string? warn = doc.RootElement.TryGetProperty("warning", out var w) ? w.GetString() : null;
                    if (string.IsNullOrWhiteSpace(warn) || !warn.Contains("This mesher has not passed the mesh checks on a wing", StringComparison.Ordinal))
                        throw new Exception($"run --experiment --mesher {mesher} missing accurate warning: {runOut}");
                    string stagedDir = Path.Combine(expRuns, "runs", doc.RootElement.GetProperty("runKey").GetString()!);
                    (string[] Present, string[] Absent) routeFiles = mesher switch
                    {
                        "gmsh" => ([GmshCase.GeoPath, GmshCase.SurfacePath], [StructuredCase.DictPath, OpenFoamCaseEmitter.CfMeshDictPath, "system/snappyHexMeshDict"]),
                        "cfmesh" => ([OpenFoamCaseEmitter.CfMeshDictPath, OpenFoamCaseEmitter.CfMeshSurfacePath], [StructuredCase.DictPath, GmshCase.GeoPath, "system/snappyHexMeshDict"]),
                        _ => (["system/snappyHexMeshDict", "system/blockMeshDict", "constant/triSurface/wing.stl"], [StructuredCase.DictPath, GmshCase.GeoPath, OpenFoamCaseEmitter.CfMeshDictPath]),
                    };
                    foreach (string reqFile in routeFiles.Present)
                        if (!File.Exists(Path.Combine(stagedDir, reqFile.Replace('/', Path.DirectorySeparatorChar))))
                            throw new Exception($"run --experiment --mesher {mesher} did not stage {reqFile}");
                    foreach (string otherFile in routeFiles.Absent)
                        if (File.Exists(Path.Combine(stagedDir, otherFile.Replace('/', Path.DirectorySeparatorChar))))
                            throw new Exception($"run --experiment --mesher {mesher} unexpectedly staged {otherFile}");
                }

                // 4. Retry of a CLI run with --first-cell override persists its mesher in the project record so CfdCaseRun.Model names that mesher instead of missing the override.
                string fcRuns = Path.Combine(root, $"fc-runs-{mesher}");
                string fcOut = Path.Combine(root, $"fc-out-{mesher}.cfdw.json");
                var fcRunOut = new StringWriter();
                int fcExit = await Cli.RunAsync(["cfd-run", "run", "example", "--experiment", "--mesher", mesher, "--first-cell", "1.15um",
                    "--out", fcOut, "--runs", fcRuns, "--distro", "cfdw-nosuch-distro-test", "--json"], fcRunOut);
                if (fcExit != 6) throw new Exception($"run --experiment --mesher {mesher} --first-cell 1.15um expected 6, got {fcExit}: {fcRunOut}");
                using (var reopened = await Cli.OpenAsync(fcOut, CancellationToken.None))
                {
                    var stored = reopened.ReadCfdLedger().Runs.Single();
                    if (stored.Integrity != CfdRecordIntegrity.Intact)
                        throw new Exception($"reopened {mesher} --first-cell run not Intact: {stored.Integrity}");
                    ContractError? retryErr = null;
                    try { CfdCaseRun.Model(reopened, CfdCaseKind.Wing, stored.Run.Op, stored.Run.Water, priorRun: stored.Run); }
                    catch (ContractError err) { retryErr = err; }
                    if (retryErr is null || retryErr.Code != CfdCaseRun.RetryChanged
                        || retryErr.Reason is not { } retryReason
                        || !retryReason.Contains($"--experiment --mesher {mesher}", StringComparison.Ordinal))
                        throw new Exception($"Retry of CLI {mesher} --first-cell run missed recorded mesher: {retryErr?.Code}: {retryErr?.Reason}");
                }
            }
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, recursive: true); }
    }

    /// <summary>W9 M3 slice 1 (2 &amp; 4): unsupported --mesher with SU2 is refused before any write in emit, run and harvest; SU2 start remains refused.</summary>
    private static async Task Su2UnsupportedMesherRefusedAsync()
    {
        string root = TestTemp.NewDirectory("cfdrun-su2-mesher-");
        try
        {
            foreach (string mesher in new[] { "gmsh", "cfmesh", "snappy" })
            {
                foreach (string[] exp in (string[][])[[], ["--experiment"]])
                {
                    string emitDir = Path.Combine(root, $"emit-{mesher}-{exp.Length}");
                    var emitOut = new StringWriter();
                    int emitExit = await Cli.RunAsync(["cfd-run", "emit", "example", "--backend", "su2", "--mesher", mesher, "--out", emitDir, "--json", .. exp], emitOut);
                    if (emitExit != 2 || Directory.Exists(emitDir))
                        throw new Exception($"SU2 emit --mesher {mesher} (exp={exp.Length}) returned {emitExit}, exists={Directory.Exists(emitDir)}: {emitOut}");
                    using (var doc = JsonDocument.Parse(emitOut.ToString()))
                    {
                        string? code = doc.RootElement.GetProperty("code").GetString();
                        string? reason = doc.RootElement.GetProperty("reason").GetString();
                        string? why = null;
                        if (code != "CFD-MESHER-UNSUPPORTED" || string.IsNullOrWhiteSpace(reason)
                            || !CfdWorkbench.Core.Studio.StudioNarrativeBuilder.IsCopyClean(reason, out why))
                            throw new Exception($"SU2 emit --mesher {mesher} bad refusal ({why}): {emitOut}");
                    }

                    string runsDir = Path.Combine(root, $"runs-{mesher}-{exp.Length}");
                    string outProj = Path.Combine(root, $"out-{mesher}-{exp.Length}.cfdw.json");
                    var runOut = new StringWriter();
                    int runExit = await Cli.RunAsync(["cfd-run", "run", "example", "--backend", "su2", "--mesher", mesher,
                        "--out", outProj, "--runs", runsDir, "--distro", "cfdw-nosuch-distro-test", "--json", .. exp], runOut);
                    if (runExit != 2 || Directory.Exists(runsDir) || File.Exists(outProj))
                        throw new Exception($"SU2 run --mesher {mesher} (exp={exp.Length}) returned {runExit}: {runOut}");
                    using (var doc = JsonDocument.Parse(runOut.ToString()))
                        if (doc.RootElement.GetProperty("code").GetString() != "CFD-MESHER-UNSUPPORTED")
                            throw new Exception($"SU2 run --mesher {mesher} expected CFD-MESHER-UNSUPPORTED: {runOut}");
                }

                // Point 3: harvest reads what is there and never judges the mesher of a case it did not make; an absent folder fails on missing folder (CFD-HARVEST-CASE), not CFD-MESHER-UNSUPPORTED.
                string absentHarvestDir = Path.Combine(root, $"harvest-{mesher}");
                var harvOut = new StringWriter();
                int harvExit = await Cli.RunAsync(["cfd-run", "harvest", "example", "--backend", "su2", "--mesher", mesher,
                    "--case", absentHarvestDir, "--run-id", Guid.NewGuid().ToString("D"), "--json"], harvOut);
                if (harvExit != 2 || Directory.Exists(absentHarvestDir))
                    throw new Exception($"SU2 harvest --mesher {mesher} returned {harvExit}: {harvOut}");
                using (var doc = JsonDocument.Parse(harvOut.ToString()))
                    if (doc.RootElement.GetProperty("code").GetString() != "CFD-HARVEST-CASE")
                        throw new Exception($"SU2 harvest --mesher {mesher} on missing dir expected CFD-HARVEST-CASE, got: {harvOut}");
            }

            // Point 3: an SU2 case without a record at high speed (where OpenFOAM uses Spalding) harvests cleanly without failing on Spalding or judging --mesher.
            string highSpeedSu2 = Path.Combine(root, "su2-high-speed-no-record");
            if (await Cli.RunAsync(["cfd-run", "emit", "example", "--backend", "su2", "--speed", "15", "--out", highSpeedSu2, "--json"], new StringWriter()) != 0)
                throw new Exception("SU2 emit at high speed (15 m/s) failed");
            File.Delete(Path.Combine(highSpeedSu2, "cfdw-case.json"));
            WriteValidSu2Outputs(highSpeedSu2);
            foreach (string[] extra in (string[][])[[], ["--mesher", "gmsh"]])
            {
                var hsOut = new StringWriter();
                int hsExit = await Cli.RunAsync(["cfd-run", "harvest", "example", "--backend", "su2", "--speed", "15",
                    "--case", highSpeedSu2, "--run-id", Guid.NewGuid().ToString("D"), "--json", .. extra], hsOut);
                if (hsExit != 0) throw new Exception($"high-speed unrecorded SU2 harvest ({string.Join(' ', extra)}) failed ({hsExit}): {hsOut}");
                using var hsDoc = JsonDocument.Parse(hsOut.ToString());
                if (hsDoc.RootElement.GetProperty("identity").GetString() != "not recorded")
                    throw new Exception($"expected not recorded identity: {hsOut}");
            }

            // External SU2 folder (only history.csv, no cfdw-case.json and no cfdw-manifest.json) also harvests cleanly at high speed with any --mesher.
            string extSu2 = Directory.CreateDirectory(Path.Combine(root, "su2-external-only")).FullName;
            WriteValidSu2Outputs(extSu2);
            var extOut = new StringWriter();
            int extExit = await Cli.RunAsync(["cfd-run", "harvest", "example", "--backend", "su2", "--mesher", "gmsh", "--speed", "15",
                "--case", extSu2, "--run-id", Guid.NewGuid().ToString("D"), "--json"], extOut);
            if (extExit != 0) throw new Exception($"external SU2 harvest failed ({extExit}): {extOut}");

            // Default SU2 (no --mesher) and explicit --mesher structured share OpenFOAM's structured wing meshHash, while cfd-run run still refuses to start SU2.
            string ofDir = Path.Combine(root, "of-structured");
            string su2BareDir = Path.Combine(root, "su2-bare");
            string su2StructDir = Path.Combine(root, "su2-structured");
            var swOf = new StringWriter();
            var swBare = new StringWriter();
            var swStruct = new StringWriter();
            if (await Cli.RunAsync(["cfd-run", "emit", "example", "--out", ofDir, "--json"], swOf) != 0 ||
                await Cli.RunAsync(["cfd-run", "emit", "example", "--backend", "su2", "--out", su2BareDir, "--json"], swBare) != 0 ||
                await Cli.RunAsync(["cfd-run", "emit", "example", "--backend", "su2", "--mesher", "structured", "--out", su2StructDir, "--json"], swStruct) != 0)
                throw new Exception("structured emit failed");
            using var docOf = JsonDocument.Parse(swOf.ToString());
            using var docBare = JsonDocument.Parse(swBare.ToString());
            using var docStruct = JsonDocument.Parse(swStruct.ToString());
            string ofMesh = docOf.RootElement.GetProperty("meshHash").GetString()!;
            if (docBare.RootElement.GetProperty("meshHash").GetString() != ofMesh ||
                docStruct.RootElement.GetProperty("meshHash").GetString() != ofMesh ||
                docBare.RootElement.GetProperty("runKey").GetString() != docStruct.RootElement.GetProperty("runKey").GetString() ||
                docBare.RootElement.GetProperty("runKey").GetString() == docOf.RootElement.GetProperty("runKey").GetString())
                throw new Exception("SU2 structured emit must share OpenFOAM meshHash with its own SU2 runKey");

            string su2Runs = Path.Combine(root, "su2-run-root");
            string su2Proj = Path.Combine(root, "su2-run.cfdw.json");
            var swRun = new StringWriter();
            int su2RunExit = await Cli.RunAsync(["cfd-run", "run", "example", "--backend", "su2", "--out", su2Proj, "--runs", su2Runs,
                "--distro", "cfdw-nosuch-distro-test", "--json"], swRun);
            using var docRun = JsonDocument.Parse(swRun.ToString());
            if (su2RunExit != 6 || docRun.RootElement.GetProperty("state").GetString() != "Unsupported" ||
                docRun.RootElement.GetProperty("lastEvent").GetProperty("code").GetString() != "CFD-BACKEND-UNSUPPORTED" ||
                docRun.RootElement.GetProperty("meshHash").GetString() != ofMesh ||
                Directory.Exists(Path.Combine(su2Runs, "runs")))
                throw new Exception($"cfd-run run --backend su2 did not stop cleanly at pipeline refusal: exit={su2RunExit}, {swRun}");
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, recursive: true); }
    }

    /// <summary>W9 M3 slice 1 (Point 2): emit writes no Route label (no mesh was made); cfd-run run writes Route only when a mesh was made, and tampering it starts nothing and fails harvest.</summary>
    private static async Task CaseRecordPinsRouteLabelOnlyAsync()
    {
        string root = TestTemp.NewDirectory("cfdrun-route-label-");
        try
        {
            foreach (var (options, expectedMesher) in new (string[] Options, string Mesher)[]
            {
                ([], "Structured"),
                (["--section", "root"], "SectionCGrid"),
                (["--experiment", "--mesher", "gmsh"], "Gmsh"),
                (["--experiment", "--mesher", "cfmesh"], "CfMesh"),
                (["--experiment", "--mesher", "snappy"], "SnappyHexMesh"),
                (["--backend", "su2"], "Structured"),
                (["--backend", "su2", "--mesher", "structured"], "Structured"),
            })
            {
                string dir = Path.Combine(root, Guid.NewGuid().ToString("N"));
                var sw = new StringWriter();
                int exit = await Cli.RunAsync(["cfd-run", "emit", "example", "--out", dir, "--json", .. options], sw);
                if (exit != 0) throw new Exception($"emit {string.Join(' ', options)} returned {exit}: {sw}");
                using (var emitReceipt = JsonDocument.Parse(sw.ToString()))
                    if (emitReceipt.RootElement.TryGetProperty("route", out _))
                        throw new Exception($"emit {string.Join(' ', options)} printed route though no mesh was made: {sw}");
                string recordPath = Path.Combine(dir, "cfdw-case.json");
                using var rec = JsonDocument.Parse(await File.ReadAllTextAsync(recordPath));
                if (rec.RootElement.TryGetProperty("Route", out var r))
                    throw new Exception($"emit {string.Join(' ', options)} wrote Route={r} though no mesh was made");
                string? mesher = rec.RootElement.GetProperty("Mesher").GetString();
                if (mesher != expectedMesher)
                    throw new Exception($"emit {string.Join(' ', options)} wrote Mesher={mesher}, expected {expectedMesher}");
            }

            // cfd-run run on structured builds constant/polyMesh in-process before checkMesh is refused by RealSolverGuard -> writes Route="structured".
            string structRuns = Path.Combine(root, "struct-runs");
            string structProj = Path.Combine(root, "struct.cfdw.json");
            var structOut = new StringWriter();
            int structExit = await Cli.RunAsync(["cfd-run", "run", "example", "--out", structProj, "--runs", structRuns,
                "--distro", "cfdw-nosuch-distro-test", "--json"], structOut);
            if (structExit != 6) throw new Exception($"structured run expected harness stop 6, got {structExit}: {structOut}");
            string structKey = JsonDocument.Parse(structOut.ToString()).RootElement.GetProperty("runKey").GetString()!;
            string structCaseDir = Path.Combine(structRuns, "runs", structKey);
            if (!File.Exists(Path.Combine(structCaseDir, "constant", "polyMesh", "points")))
                throw new Exception("expected in-process structured mesh in constant/polyMesh");
            string structRecordFile = Path.Combine(structCaseDir, "cfdw-case.json");
            if (!File.Exists(structRecordFile))
                throw new Exception("structured run made constant/polyMesh without writing cfdw-case.json");
            using (var structRec = JsonDocument.Parse(await File.ReadAllTextAsync(structRecordFile)))
                if (!structRec.RootElement.TryGetProperty("Route", out var sr) || sr.GetString() != "structured")
                    throw new Exception($"expected Route=structured on made mesh, got: {await File.ReadAllTextAsync(structRecordFile)}");

            // cfd-run run --experiment --mesher gmsh under RealSolverGuard makes no mesh -> no Route label.
            string gmshRuns = Path.Combine(root, "gmsh-runs");
            string gmshProj = Path.Combine(root, "gmsh.cfdw.json");
            var gmshOut = new StringWriter();
            await Cli.RunAsync(["cfd-run", "run", "example", "--experiment", "--mesher", "gmsh", "--out", gmshProj, "--runs", gmshRuns,
                "--distro", "cfdw-nosuch-distro-test", "--json"], gmshOut);
            string gmshKey = JsonDocument.Parse(gmshOut.ToString()).RootElement.GetProperty("runKey").GetString()!;
            string gmshRecordFile = Path.Combine(gmshRuns, "runs", gmshKey, "cfdw-case.json");
            if (File.Exists(gmshRecordFile) && JsonDocument.Parse(await File.ReadAllTextAsync(gmshRecordFile)).RootElement.TryGetProperty("Route", out _))
                throw new Exception("gmsh run that made no mesh must write no Route label");

            // Tampering Route in a meshed folder's cfdw-case.json (including with an executable-looking string) starts nothing and is refused by harvest as a label mismatch.
            WriteValidOpenFoamOutputs(structCaseDir, "840");
            await File.WriteAllTextAsync(Path.Combine(structCaseDir, "log.mpirun"), CfdWorkbench.Tests.Shared.FakeCfdRunSubstrate.SolverLog(840) + "End\n");
            string cleanRecord = await File.ReadAllTextAsync(structRecordFile);
            await File.WriteAllTextAsync(structRecordFile, cleanRecord.Replace("\"Route\": \"structured\"", "\"Route\": \"/bin/sh\"", StringComparison.Ordinal));
            var harvOut = new StringWriter();
            int harvExit = await Cli.RunAsync(["cfd-run", "harvest", "example", "--case", structCaseDir, "--run-id", Guid.NewGuid().ToString("D"), "--json"], harvOut);
            if (harvExit != 2 || !harvOut.ToString().Contains("CFD-HARVEST-CASE", StringComparison.Ordinal) ||
                !harvOut.ToString().Contains("the route", StringComparison.Ordinal))
                throw new Exception($"tampered Route in cfdw-case.json was not refused by harvest: {harvExit}: {harvOut}");
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, recursive: true); }
    }

    /// <summary>W9 M3 slice 1 (5): old emitted OpenFOAM and SU2 case folders without Route in cfdw-case.json, and old project run records without it, open as before.</summary>
    private static async Task OldCasesWithoutRouteOpenAsBeforeAsync()
    {
        string root = TestTemp.NewDirectory("cfdrun-old-records-");
        try
        {
            // 1. Emitted OpenFOAM cfdw-case.json (which carries no Route because no mesh was made) harvests cleanly with its recorded hashes.
            string oldOfDir = Path.Combine(root, "old-of");
            var emitOf = new StringWriter();
            if (await Cli.RunAsync(["cfd-run", "emit", "example", "--out", oldOfDir, "--json"], emitOf) != 0)
                throw new Exception($"emit failed: {emitOf}");
            using var emitOfDoc = JsonDocument.Parse(emitOf.ToString());
            string expectedOfKey = emitOfDoc.RootElement.GetProperty("runKey").GetString()!;
            string ofRecordPath = Path.Combine(oldOfDir, "cfdw-case.json");
            string rawOfRecord = await File.ReadAllTextAsync(ofRecordPath);
            if (rawOfRecord.Contains("\"Route\"", StringComparison.Ordinal))
                throw new Exception("emit must not write Route when no mesh was made");
            WriteValidOpenFoamOutputs(oldOfDir, "840");
            await File.WriteAllTextAsync(Path.Combine(oldOfDir, "log.mpirun"), CfdWorkbench.Tests.Shared.FakeCfdRunSubstrate.SolverLog(840) + "End\n");

            var harvOf = new StringWriter();
            int harvOfExit = await Cli.RunAsync(["cfd-run", "harvest", "example", "--case", oldOfDir, "--run-id", Guid.NewGuid().ToString("D"), "--json"], harvOf);
            if (harvOfExit != 0) throw new Exception($"old OpenFOAM folder without Route failed harvest ({harvOfExit}): {harvOf}");
            using (var doc = JsonDocument.Parse(harvOf.ToString()))
                if (doc.RootElement.GetProperty("identity").GetString() != "recorded" ||
                    doc.RootElement.GetProperty("runKey").GetString() != expectedOfKey)
                    throw new Exception($"old OpenFOAM harvest lost recorded identity: {harvOf}");

            // 2. Pre-M3 SU2 folder whose cfdw-case.json had Mesher="none" and no Route field still harvests cleanly with its pre-M3 hashes.
            string oldSu2Dir = Path.Combine(root, "old-su2");
            Directory.CreateDirectory(oldSu2Dir);
            string legacySu2Key, legacySu2Mesh, legacySu2ModelHash;
            using (var session = new AuthoringSession())
            {
                session.Open(Cli.ExampleBytes(), Guid.NewGuid().ToString("D"), true);
                var op = OperatingPoints.Custom(7.0, 3.0, 0.5);
                var water = WaterTable.At(OperatingPoints.DefaultTemperatureC, OperatingPoints.SaltSalinityGPerKg);
                var legacySu2 = CfdCaseModels.Wing(session, CfdBackendKind.Su2, op, water);
                foreach (var (rel, content) in Su2CaseEmitter.EmitConfigFiles(legacySu2))
                    await File.WriteAllTextAsync(Path.Combine(oldSu2Dir, rel), content, new UTF8Encoding(false));
                legacySu2Key = legacySu2.ComputeCaseKey();
                legacySu2Mesh = legacySu2.ComputeMeshHash();
                legacySu2ModelHash = legacySu2.ComputeCaseModelHash();
                string legacyRecord = JsonSerializer.Serialize(new
                {
                    Backend = "Su2",
                    Mesher = "none",
                    MesherRevision = 1,
                    legacySu2.Inputs.SurfaceHash,
                    legacySu2.Op.AlphaDeg,
                    SpeedMetersPerSecond = legacySu2.Op.Speed,
                    legacySu2.Water.TemperatureC,
                    legacySu2.Water.SalinityGPerKg,
                    WallTreatment = "WallResolved",
                    legacySu2.EffectiveMesh.FirstLayerHeightMeters,
                    CaseModelHash = legacySu2ModelHash,
                    MeshHash = legacySu2Mesh,
                    RunKey = legacySu2Key
                }, new JsonSerializerOptions { WriteIndented = true });
                await File.WriteAllTextAsync(Path.Combine(oldSu2Dir, "cfdw-case.json"), legacyRecord.Replace("\r\n", "\n", StringComparison.Ordinal), new UTF8Encoding(false));

                // 3. Old project file with a sealed CfdRunRecord (no route field) opens and reports Intact in cfd-run status.
                var ofModel = CfdCaseModels.WingRun(session, op, water);
                var events = new[] { CfdRunStateMachine.CreatePending(Guid.NewGuid().ToString("D"), DateTimeOffset.UtcNow) };
                events = CfdRunStateMachine.TransitionToFailed(events, DateTimeOffset.UtcNow, "CFD-SOLVE-FAILED", "stopped").ToArray();
                var oldRun = CfdRunRecords.Seal(new CfdRunRecord(
                    events[0].Sequence == 0 ? Guid.NewGuid().ToString("D") : Guid.NewGuid().ToString("D"),
                    null, null, 0, ofModel.ComputeCaseKey(), new string('0', 64), ofModel.ComputeCaseModelHash(), ofModel.ComputeMeshHash(),
                    CfdCaseModels.OpenFoamPin, ofModel.Inputs, ofModel.Water, ofModel.Op, ofModel.Reference,
                    null, null, new CfdRunResources(null, 0, 0, null, null), null, events));
                session.RecordCfdRun(oldRun);
                string projPath = Path.Combine(root, "old-project.cfdw.json");
                await File.WriteAllBytesAsync(projPath, session.SaveImage());
                var statusOut = new StringWriter();
                int statusExit = await Cli.RunAsync(["cfd-run", "status", projPath, "--json"], statusOut);
                if (statusExit != 0) throw new Exception($"old project status returned {statusExit}: {statusOut}");
                using var stDoc = JsonDocument.Parse(statusOut.ToString());
                var runRow = stDoc.RootElement.GetProperty("runs").EnumerateArray().Single();
                if (runRow.GetProperty("integrity").GetString() != "Intact" || runRow.GetProperty("runKey").GetString() != ofModel.ComputeCaseKey())
                    throw new Exception($"old project run record did not open Intact: {statusOut}");
            }
            WriteValidSu2Outputs(oldSu2Dir);
            var harvSu2 = new StringWriter();
            int harvSu2Exit = await Cli.RunAsync(["cfd-run", "harvest", "example", "--backend", "su2", "--case", oldSu2Dir,
                "--run-id", Guid.NewGuid().ToString("D"), "--json"], harvSu2);
            if (harvSu2Exit != 0) throw new Exception($"pre-M3 SU2 folder without Route failed harvest ({harvSu2Exit}): {harvSu2}");
            using (var doc = JsonDocument.Parse(harvSu2.ToString()))
                if (doc.RootElement.GetProperty("identity").GetString() != "recorded" ||
                    doc.RootElement.GetProperty("runKey").GetString() != legacySu2Key ||
                    doc.RootElement.GetProperty("meshHash").GetString() != legacySu2Mesh)
                    throw new Exception($"pre-M3 SU2 harvest changed recorded hashes: {harvSu2}");
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, recursive: true); }
    }
}
