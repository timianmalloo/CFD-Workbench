using System.Text.Json;
using System.Text.RegularExpressions;
using CfdWorkbench.Cli;
using CfdWorkbench.Core.Assistant;
using CfdWorkbench.Core.Studio;

/// <summary>
/// Wave 1 (`w1a-studio-core`) CLI walking-skeleton checks for <c>cfd-workbench studio</c>:
/// <c>cmd</c> (<c>/seed</c>, <c>/edit</c>, refusal + repair, <c>/undo</c>), <c>parse-foilreq</c>,
/// <c>compile-simreq</c> (the wing run's own cases, M4-linted), and <c>inspect</c> (<c>P1..P5</c> + 3-part narrative).
/// </summary>
internal static class StudioCliTests
{
    private static readonly Regex Lab01BannedRegex = new(
        @"(?i)(?<![A-Za-z0-9-])(?:optimized|best|recommended|validated|certified|cavitation-free|ventilation-safe)(?![A-Za-z0-9-])",
        RegexOptions.CultureInvariant);

    public static async Task<int> RunAsync(string[]? only = null)
    {
        int matched = 0;
        int failures = 0;
        async Task<int> Check(string name, Func<Task> body)
        {
            if (only is { Length: > 0 } && !only.Any(p => name.StartsWith(p, StringComparison.Ordinal))) return 0;
            matched++;
            return await RunOne(name, body);
        }
        failures += await Check("StudioCli_SeedEditRefusalUndoAndInspect_RoundTrips", TestSeedEditRefusalUndoAndInspectAsync);
        failures += await Check("StudioCli_MultiLineExecBatch_ContinuationAndFailFast", TestMultiLineExecBatchAndFailFastAsync);
        failures += await Check("StudioCli_ParseFoilReqAndCompileSimReq_M4Clean", TestParseFoilReqAndCompileSimReqAsync);
        failures += await Check("StudioCli_OversizeFoilReq_ReturnsExit4DslLimit", TestOversizeFoilReqReturnsExit4Async);
        failures += await Check("StudioCli_ExplainFoilSectionChoice_OfflineZeroMutationAndJsonParity", TestExplainFoilSectionChoiceAsync);
        if (only is { Length: > 0 } && matched == 0) { Console.WriteLine("FAIL SELECTOR " + string.Join(',', only) + " matched no check"); failures++; }
        return failures;
    }

    private static async Task<int> RunOne(string name, Func<Task> check)
    {
        try
        {
            await check();
            Console.WriteLine("PASS " + name);
            return 0;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"FAIL {name} {ex.GetType().Name}: {ex.Message}");
            return 1;
        }
    }

    private static async Task TestSeedEditRefusalUndoAndInspectAsync()
    {
        string workDir = TestTemp.NewDirectory("studio-cli-");
        string projectPath = Path.Combine(workDir, "wave920.cfdw.json");
        try
        {
            // 1. Seed a new project via `cfd-workbench studio cmd new --exec "/seed wingfoil-surf --acknowledge-flagged" --out <path> --json`
            var outSeed = new StringWriter();
            int exit = await Cli.RunAsync(["studio", "cmd", "new", "--exec", "/seed wingfoil-surf --acknowledge-flagged", "--out", projectPath, "--json"], outSeed);
            if (exit != 0) throw new Exception($"studio seed exited {exit}: {outSeed}");
            string r1Hash;
            using (var doc = JsonDocument.Parse(outSeed.ToString()))
            {
                var root = doc.RootElement;
                if (!root.GetProperty("succeeded").GetBoolean()) throw new Exception($"seed not succeeded: {outSeed}");
                r1Hash = root.GetProperty("surfaceHash").GetString()!;
            }

            // 2. Apply /edit washout -0.6deg -> updates surfaceHash and persists Envelope.Studio.
            var outEdit = new StringWriter();
            exit = await Cli.RunAsync(["studio", "cmd", projectPath, "--exec", "/edit washout -0.6deg", "--out", projectPath, "--json"], outEdit);
            if (exit != 0) throw new Exception($"studio edit exited {exit}: {outEdit}");
            string r2Hash;
            using (var doc = JsonDocument.Parse(outEdit.ToString()))
            {
                var root = doc.RootElement;
                if (!root.GetProperty("succeeded").GetBoolean()) throw new Exception($"edit not succeeded: {outEdit}");
                r2Hash = root.GetProperty("surfaceHash").GetString()!;
                if (r2Hash == r1Hash) throw new Exception("washout edit did not change surfaceHash");
            }

            // 3. Infeasible /edit tip 95mm -> refused with exit 2 and a feasible repair command; file unchanged.
            var outRefuse = new StringWriter();
            exit = await Cli.RunAsync(["studio", "cmd", projectPath, "--exec", "/edit tip 95mm", "--json"], outRefuse);
            if (exit != 2) throw new Exception($"expected exit 2 on infeasible tip edit, got {exit}: {outRefuse}");
            using (var doc = JsonDocument.Parse(outRefuse.ToString()))
            {
                var root = doc.RootElement;
                if (root.GetProperty("succeeded").GetBoolean()) throw new Exception("infeasible tip edit must fail");
                string? repair = root.GetProperty("repairCommand").GetString();
                if (string.IsNullOrWhiteSpace(repair) || !repair.StartsWith("/edit tip ", StringComparison.Ordinal))
                    throw new Exception($"missing feasible repairCommand: {outRefuse}");
            }

            // 4. /undo restores r1Hash byte-for-byte.
            var outUndo = new StringWriter();
            exit = await Cli.RunAsync(["studio", "cmd", projectPath, "--exec", "/undo", "--out", projectPath, "--json"], outUndo);
            if (exit != 0) throw new Exception($"studio undo exited {exit}: {outUndo}");
            using (var doc = JsonDocument.Parse(outUndo.ToString()))
            {
                if (doc.RootElement.GetProperty("surfaceHash").GetString() != r1Hash)
                    throw new Exception($"undo did not restore r1Hash ({r1Hash}): {outUndo}");
            }

            // 5. studio inspect <project> --json verifies Envelope.Studio, P1..P5 ledger, and LAB-01 clean 3-part narrative.
            var outInspect = new StringWriter();
            exit = await Cli.RunAsync(["studio", "inspect", projectPath, "--json"], outInspect);
            if (exit != 0) throw new Exception($"studio inspect exited {exit}: {outInspect}");
            using (var doc = JsonDocument.Parse(outInspect.ToString()))
            {
                var root = doc.RootElement;
                if (!root.GetProperty("hasStudio").GetBoolean() || !root.GetProperty("valid").GetBoolean())
                    throw new Exception($"studio inspect expected valid=true: {outInspect}");
                if (root.GetProperty("proof").GetProperty("gates").GetArrayLength() != 5)
                    throw new Exception("studio inspect must report all 5 proof gates P1..P5");
                // Item 29: the console edits without sizing the wing, so P2 is clarifying ("sizing has not run"), never met.
                var p2 = root.GetProperty("proof").GetProperty("gates").EnumerateArray().Single(g => g.GetProperty("gateId").GetString() == StudioProofGateIds.P2);
                var p2Status = p2.GetProperty("status");
                bool clarifying = p2Status.ValueKind == JsonValueKind.String
                    ? p2Status.GetString() == nameof(StudioProofStatus.Clarifying)
                    : p2Status.GetInt32() == (int)StudioProofStatus.Clarifying;
                if (!clarifying || p2.GetProperty("summary").GetString() != StudioProofLedger.P2SizingNotRun)
                    throw new Exception($"P2 after a console edit must say sizing has not run: {p2}");
                string narrativeText = root.GetProperty("narrative").GetProperty("fullPlainText").GetString() ?? "";
                if (string.IsNullOrWhiteSpace(narrativeText) || !Lab01CopyLint.CheckText(narrativeText).Passed || Lab01BannedRegex.IsMatch(narrativeText))
                    throw new Exception($"studio inspect narrative failed LAB-01 check: {narrativeText}");
            }
        }
        finally
        {
            if (Directory.Exists(workDir)) Directory.Delete(workDir, recursive: true);
        }
    }

    private static async Task TestMultiLineExecBatchAndFailFastAsync()
    {
        string workDir = TestTemp.NewDirectory("studio-cli-batch-");
        string projectPath = Path.Combine(workDir, "batch.cfdw.json");
        try
        {
            // 1. Backslash-continued single /seed command succeeds with single-command JSON contract.
            var outSeed = new StringWriter();
            string continuedSeed = "/seed wingfoil-surf \\\r\n  --max-span 920mm \\\r\n  --acknowledge-flagged";
            int exit = await Cli.RunAsync(["studio", "cmd", "new", "--exec", continuedSeed, "--out", projectPath, "--json"], outSeed);
            if (exit != 0) throw new Exception($"continued seed exited {exit}: {outSeed}");
            string r1Hash;
            using (var doc = JsonDocument.Parse(outSeed.ToString()))
            {
                var root = doc.RootElement;
                if (!root.GetProperty("succeeded").GetBoolean()) throw new Exception($"continued seed failed: {outSeed}");
                r1Hash = root.GetProperty("surfaceHash").GetString()!;
            }

            // 2. Multi-line batch with # comments executes all valid commands sequentially.
            var outBatch = new StringWriter();
            string batchCmds = "# multi-step tuning\n/edit washout -0.6deg\n\n/edit tc 11.4%";
            exit = await Cli.RunAsync(["studio", "cmd", projectPath, "--exec", batchCmds, "--out", projectPath, "--json"], outBatch);
            if (exit != 0) throw new Exception($"multi-line batch exited {exit}: {outBatch}");
            string r2Hash;
            using (var doc = JsonDocument.Parse(outBatch.ToString()))
            {
                var root = doc.RootElement;
                if (!root.GetProperty("succeeded").GetBoolean()) throw new Exception($"batch failed: {outBatch}");
                if (root.GetProperty("executedCount").GetInt32() != 2 || root.GetProperty("totalCount").GetInt32() != 2)
                    throw new Exception($"expected 2/2 executed commands: {outBatch}");
                r2Hash = root.GetProperty("surfaceHash").GetString()!;
                if (r2Hash == r1Hash) throw new Exception("batch edits did not change surfaceHash");
            }

            // 3. Fail-fast batch stops on first refusal (exit 2), never executes step 3, and leaves file untouched.
            byte[] beforeFailFast = await File.ReadAllBytesAsync(projectPath);
            var outFailFast = new StringWriter();
            string failFastBatch = "/edit washout -0.2deg\n/edit tip 95mm\n/edit span 980mm";
            exit = await Cli.RunAsync(["studio", "cmd", projectPath, "--exec", failFastBatch, "--out", projectPath, "--json"], outFailFast);
            if (exit != 2) throw new Exception($"expected exit 2 on fail-fast refusal, got {exit}: {outFailFast}");
            using (var doc = JsonDocument.Parse(outFailFast.ToString()))
            {
                var root = doc.RootElement;
                if (root.GetProperty("succeeded").GetBoolean()) throw new Exception($"fail-fast batch must report succeeded=false: {outFailFast}");
                if (root.GetProperty("failedIndex").GetInt32() != 1)
                    throw new Exception($"expected failedIndex=1: {outFailFast}");
                if (root.GetProperty("executedCount").GetInt32() != 2 || root.GetProperty("totalCount").GetInt32() != 3)
                    throw new Exception($"fail-fast must stop after step 1 (executedCount=2 of 3): {outFailFast}");
                string? repair = root.GetProperty("repairCommand").GetString();
                if (string.IsNullOrWhiteSpace(repair) || !repair.StartsWith("/edit tip ", StringComparison.Ordinal))
                    throw new Exception($"fail-fast refusal missing repairCommand: {outFailFast}");
            }
            byte[] afterFailFast = await File.ReadAllBytesAsync(projectPath);
            if (!beforeFailFast.AsSpan().SequenceEqual(afterFailFast))
                throw new Exception("Failed batch must not overwrite --out project file.");
        }
        finally
        {
            if (Directory.Exists(workDir)) Directory.Delete(workDir, recursive: true);
        }
    }

    private static async Task TestParseFoilReqAndCompileSimReqAsync()
    {
        string workDir = TestTemp.NewDirectory("studio-cli-req-");
        string foilReqPath = Path.Combine(workDir, "wave.foilreq");
        string simReqPath = Path.Combine(workDir, "wave.simreq");
        string emitDir = Path.Combine(workDir, "case-out");
        string projectPath = Path.Combine(workDir, "wave.cfdw.json");
        try
        {
            const string foilReqText = """
                foilreq "2.0" {
                  brief { discipline: wingfoil-surf; skill: advanced; }
                  rider { mass: 90 kg @stated; }
                  water { kind: salt @defaulted; temp: 15 C @defaulted; depth_ref: 0.45 m @stated; }
                  stiffness {
                    construction: monolithic_spar @stated;
                    laminate: ud-sm-carbon-135 @stated;
                    fiber_bias_deg: 10 deg @stated;
                    load_factor: 1.0 @stated;
                    scope: "sizing-only-not-structural-signoff";
                  }
                }
                """;
            await File.WriteAllTextAsync(foilReqPath, foilReqText);

            var outParse = new StringWriter();
            int exit = await Cli.RunAsync(["studio", "parse-foilreq", foilReqPath, "--json"], outParse);
            if (exit != 0) throw new Exception($"parse-foilreq exited {exit}: {outParse}");
            using (var doc = JsonDocument.Parse(outParse.ToString()))
            {
                if (!doc.RootElement.GetProperty("valid").GetBoolean() ||
                    doc.RootElement.GetProperty("version").GetString() != "2.0")
                    throw new Exception($"unexpected parse-foilreq payload: {outParse}");
            }

            // Seed project to get exact SurfaceHash, then compile SimReq 1.0 and emit case files.
            var outSeed = new StringWriter();
            exit = await Cli.RunAsync(["studio", "cmd", "new", "--exec", "/seed wingfoil-surf --acknowledge-flagged", "--out", projectPath, "--json"], outSeed);
            if (exit != 0) throw new Exception($"seed for simreq exited {exit}: {outSeed}");
            string surfaceHash;
            using (var doc = JsonDocument.Parse(outSeed.ToString()))
                surfaceHash = doc.RootElement.GetProperty("surfaceHash").GetString()!;

            string simReqText = $$"""
                simreq "1.0" {
                  target { revision: r1; surface_hash: "{{surfaceHash}}"; }
                  scenarios {
                    point drop_25kn {
                      intent: "25 kn steep drop";
                      speed: 25 kn @stated;
                      trim: hold_load(1050 N) @stated;
                      depth_ref: 0.45 m @stated;
                    }
                  }
                  physics { regime: steady_rans_SpalartAllmaras; water: ittc_seawater(15 C); cavitation_mode: single_phase_cp_screen; }
                  verification { mesher: structured @defaulted; density: standard @defaulted; yplus_p95_max: 1.0; cl_half_band: 0.001; cd_half_band: 0.0002; max_iterations: 2000; }
                  execution { pressure_arm: cpu_gamg @defaulted; in_situ_interval: 500; est_wall_minutes: 15; }
                }
                """;
            await File.WriteAllTextAsync(simReqPath, simReqText);

            var outCompile = new StringWriter();
            exit = await Cli.RunAsync(["studio", "compile-simreq", projectPath, "--simreq", simReqPath, "--emit-dir", emitDir, "--json"], outCompile);
            if (exit != 0) throw new Exception($"compile-simreq exited {exit}: {outCompile}");
            using (var doc = JsonDocument.Parse(outCompile.ToString()))
            {
                var root = doc.RootElement;
                if (!root.GetProperty("m4LintPassed").GetBoolean() || root.GetProperty("cases").GetArrayLength() != 1)
                    throw new Exception($"unexpected compile-simreq payload: {outCompile}");
                double alpha = root.GetProperty("cases")[0].GetProperty("alphaDeg").GetDouble();
                if (alpha is not (>= -4 and <= 10)) throw new Exception($"the angle that holds the load is out of range: {outCompile}");
            }

            string turbulence = await File.ReadAllTextAsync(Path.Combine(emitDir, "drop_25kn", "constant", "turbulenceProperties"));
            if (!turbulence.Contains("SpalartAllmaras", StringComparison.Ordinal))
                throw new Exception("The emitted case has another turbulence model than the wing run.");

            // A setting the wing run does not have is refused, not dropped: an older setup's turbulence model, a finer mesh, the graphics card.
            foreach (var (from, to) in new[] { ("steady_rans_SpalartAllmaras", "steady_rans_kOmegaSST"), ("density: standard", "density: fine"), ("cpu_gamg", "gpu_petsc4foam") })
            {
                await File.WriteAllTextAsync(simReqPath, simReqText.Replace(from, to, StringComparison.Ordinal));
                var refused = new StringWriter();
                if (await Cli.RunAsync(["studio", "compile-simreq", projectPath, "--simreq", simReqPath, "--json"], refused) != 2 ||
                    !refused.ToString().Contains("STU-SOLVE-SETTING", StringComparison.Ordinal))
                    throw new Exception($"{to} must be refused: {refused}");
            }

            // W9 M3 slice 1 (Point 1): non-structured meshers in compile-simreq are refused before any write, naming cfd-run --experiment.
            foreach (string mesher in new[] { "gmsh", "cfmesh", "snappy" })
            {
                string refusedEmitDir = Path.Combine(workDir, $"refused-emit-{mesher}");
                await File.WriteAllTextAsync(simReqPath, simReqText.Replace("mesher: structured", $"mesher: {mesher}", StringComparison.Ordinal));
                var refused = new StringWriter();
                int mExit = await Cli.RunAsync(["studio", "compile-simreq", projectPath, "--simreq", simReqPath, "--emit-dir", refusedEmitDir, "--json"], refused);
                if (mExit != 2 || Directory.Exists(refusedEmitDir) || !refused.ToString().Contains("STU-SOLVE-SETTING", StringComparison.Ordinal)
                    || !refused.ToString().Contains("cfd-run", StringComparison.Ordinal)
                    || !refused.ToString().Contains("--experiment", StringComparison.Ordinal))
                    throw new Exception($"compile-simreq mesher {mesher} expected STU-SOLVE-SETTING before write naming cfd-run --experiment, got {mExit} (exists={Directory.Exists(refusedEmitDir)}): {refused}");
            }
        }
        finally
        {
            if (Directory.Exists(workDir)) Directory.Delete(workDir, recursive: true);
        }
    }

    private static async Task TestOversizeFoilReqReturnsExit4Async()
    {
        string workDir = TestTemp.NewDirectory("studio-cli-limit-");
        string bigPath = Path.Combine(workDir, "oversize.foilreq");
        try
        {
            await File.WriteAllTextAsync(bigPath, new string(' ', 200_000));
            var outBig = new StringWriter();
            int exit = await Cli.RunAsync(["studio", "parse-foilreq", bigPath, "--json"], outBig);
            if (exit != 4) throw new Exception($"Expected exit 4 on oversize .foilreq, got {exit}: {outBig}");
            using var doc = JsonDocument.Parse(outBig.ToString());
            if (doc.RootElement.GetProperty("code").GetString() != "DSL-LIMIT")
                throw new Exception($"Expected code DSL-LIMIT, got: {outBig}");
        }
        finally
        {
            if (Directory.Exists(workDir)) Directory.Delete(workDir, recursive: true);
        }
    }

    private static async Task TestExplainFoilSectionChoiceAsync()
    {
        var outEmpty = new StringWriter();
        int exitEmpty = await Cli.RunAsync(["studio", "cmd", "new", "--exec", "/explain the foil section choice", "--json"], outEmpty);
        if (exitEmpty != 2)
            throw new Exception($"Expected exit 2 (DOC-EMPTY) on /explain without foil, got {exitEmpty}: {outEmpty}");

        string workDir = TestTemp.NewDirectory("studio-cli-explain-");
        string projectPath = Path.Combine(workDir, "explain-surf.cfdw.json");
        try
        {
            var outSeed = new StringWriter();
            int exitSeed = await Cli.RunAsync(["studio", "cmd", "new", "--exec", "/seed wingfoil-surf --acknowledge-flagged", "--out", projectPath, "--json"], outSeed);
            if (exitSeed != 0)
                throw new Exception($"Seed failed ({exitSeed}): {outSeed}");
            string seedHash;
            using (var seedDoc = JsonDocument.Parse(outSeed.ToString()))
                seedHash = seedDoc.RootElement.GetProperty("surfaceHash").GetString()!;

            var outExplain = new StringWriter();
            int exitExplain = await Cli.RunAsync(["studio", "cmd", projectPath, "--exec", "/explain the foil section choice", "--json"], outExplain);
            if (exitExplain != 0)
                throw new Exception($"Expected exit 0 on /explain, got {exitExplain}: {outExplain}");

            using var doc = JsonDocument.Parse(outExplain.ToString());
            var root = doc.RootElement;
            if (!root.GetProperty("succeeded").GetBoolean() || root.GetProperty("mutatedGeometry").GetBoolean())
                throw new Exception($"Expected succeeded=true and mutatedGeometry=false: {outExplain}");
            if (root.GetProperty("surfaceHash").GetString() != seedHash)
                throw new Exception("Running /explain must leave surfaceHash byte-identical.");
            string receipt = root.GetProperty("receipt").GetString() ?? "";
            if (!receipt.Contains("cfdw-surf-118", StringComparison.OrdinalIgnoreCase) ||
                !receipt.Contains("16.2 mm physical root depth", StringComparison.OrdinalIgnoreCase) ||
                !receipt.Contains("camber", StringComparison.OrdinalIgnoreCase))
            {
                throw new Exception($"CLI /explain receipt missing section profile, physical root depth, and camber rationale: {receipt}");
            }
            if (Lab01BannedRegex.IsMatch(receipt))
                throw new Exception($"CLI /explain receipt tripped LAB-01 banned superlative: {receipt}");
        }
        finally
        {
            if (Directory.Exists(workDir)) Directory.Delete(workDir, recursive: true);
        }
    }
}
