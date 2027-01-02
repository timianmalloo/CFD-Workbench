using System.Text;
using System.Text.Json;
using CfdWorkbench.Cli;
using CfdWorkbench.Core;
using CfdWorkbench.Core.Assistant;
using CfdWorkbench.Core.WingDesign;

internal static class WingGoalSeekVerbTests
{
    public static async Task<int> RunAsync()
    {
        int failures = 0;

        void Pass(string name) => Console.WriteLine($"PASS {name}");
        void Fail(string name, Exception ex)
        {
            Console.WriteLine($"FAIL {name} {ex.GetType().Name}: {ex.Message}");
            failures++;
        }

        async Task RunCheck(string name, Func<Task> body)
        {
            try { await body(); Pass(name); }
            catch (Exception ex) { Fail(name, ex); }
        }

        await RunCheck("Cli_WingUsage_ReturnsExit2AndLab01Clean", async () =>
        {
            var outWriter = new StringWriter();
            int exit = await Cli.RunAsync(["wing"], outWriter);
            if (exit != 2) throw new Exception($"Expected exit 2, got {exit}");
            string text = outWriter.ToString();
            if (!text.Contains("brief", StringComparison.Ordinal) ||
                !text.Contains("strategize", StringComparison.Ordinal) ||
                !text.Contains("goal-seek", StringComparison.Ordinal) ||
                !text.Contains("explain", StringComparison.Ordinal))
                throw new Exception($"Usage missing subcommands: {text}");
            var lines = text.Split('\n', StringSplitOptions.RemoveEmptyEntries);
            if (lines.Length > 25) throw new Exception($"Usage exceeded 25 lines: {lines.Length}");
            var lint = Lab01CopyLint.CheckText(text);
            if (!lint.Passed) throw new Exception($"LAB-01 violation: {lint.Violations[0].Snippet}");
        });

        await RunCheck("Cli_WingBrief_Admitted19_5Kn_ExactIttcAndOutFile", async () =>
        {
            string dir = TestTemp.NewDirectory("wing-");
            try
            {
                string outFile = Path.Combine(dir, "brief.json");
                var outWriter = new StringWriter();
                int exit = await Cli.RunAsync([
                    "wing", "brief",
                    "--discipline", "downwind",
                    "--load-n", "1050",
                    "--speeds-kn", "9.5,14.0,19.5",
                    "--depth-m", "0.45",
                    "--max-span-m", "1.10",
                    "--area-cm2", "1060",
                    "--fuselage-mm", "640",
                    "--out", outFile,
                    "--json"
                ], outWriter);
                if (exit != 0) throw new Exception($"Expected exit 0, got {exit}: {outWriter}");
                using var doc = JsonDocument.Parse(outWriter.ToString());
                var root = doc.RootElement;
                if (root.GetProperty("schemaVersion").GetInt32() != 1) throw new Exception("schemaVersion != 1");
                if (root.GetProperty("artifactKind").GetString() != "wing-brief") throw new Exception("artifactKind != wing-brief");
                if (!root.GetProperty("insideAdmittedReBracket").GetBoolean()) throw new Exception("Expected insideAdmittedReBracket == true");
                if (root.GetProperty("operatingTargets").GetArrayLength() != 3) throw new Exception("Expected 3 operating targets");

                var t0 = root.GetProperty("operatingTargets")[0];
                if (!(Math.Abs(t0.GetProperty("dynamicPressurePa").GetDouble() - 12253.21) <= 1.0))
                    throw new Exception("Unexpected q at 9.5 kn: " + t0.GetProperty("dynamicPressurePa"));
                if (!File.Exists(outFile)) throw new Exception("Expected --out file to be written atomically");
                string fileJson = await File.ReadAllTextAsync(outFile, Encoding.UTF8);
                using var fileDoc = JsonDocument.Parse(fileJson);
                if (fileDoc.RootElement.GetProperty("briefBlake3").GetString() != root.GetProperty("briefBlake3").GetString())
                    throw new Exception("brief.json hash mismatch vs stdout");
            }
            finally
            {
                if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
            }
        });

        await RunCheck("Cli_WingBrief_22Kn_EmitsReAboveAdmittedMaxWarning", async () =>
        {
            var outWriter = new StringWriter();
            int exit = await Cli.RunAsync([
                "wing", "brief",
                "--discipline", "downwind",
                "--load-n", "1050",
                "--speeds-kn", "9.5,14.0,22.0",
                "--depth-m", "0.45",
                "--max-span-m", "1.10",
                "--area-cm2", "1060",
                "--fuselage-mm", "640",
                "--json"
            ], outWriter);
            if (exit != 0) throw new Exception($"Expected exit 0, got {exit}: {outWriter}");
            using var doc = JsonDocument.Parse(outWriter.ToString());
            var root = doc.RootElement;
            if (root.GetProperty("insideAdmittedReBracket").GetBoolean())
                throw new Exception("Expected insideAdmittedReBracket == false at 22.0 kn");
            bool hasWarn = root.GetProperty("warnings").EnumerateArray()
                .Any(w => w.GetProperty("code").GetString() == "ReAboveAdmittedMax");
            if (!hasWarn) throw new Exception("Expected ReAboveAdmittedMax warning");
        });

        await RunCheck("Cli_WingBrief_InvalidInputs_Exit2WithCode", async () =>
        {
            var outWriter = new StringWriter();
            int exit = await Cli.RunAsync([
                "wing", "brief", "--discipline", "downwind", "--load-n", "1050",
                "--speeds-kn", "18,12", "--depth-m", "0.45", "--json"
            ], outWriter);
            if (exit != 2 || !outWriter.ToString().Contains("WING-BRIEF-INVALID", StringComparison.Ordinal))
                throw new Exception($"Expected exit 2 WING-BRIEF-INVALID, got {exit}: {outWriter}");

            outWriter.GetStringBuilder().Clear();
            exit = await Cli.RunAsync([
                "wing", "brief", "--discipline", "downwind", "--load-n", "1050",
                "--speeds-kn", "9.5,14.0", "--depth-m", "0", "--json"
            ], outWriter);
            if (exit != 2 || !outWriter.ToString().Contains("WING-BRIEF-INVALID", StringComparison.Ordinal))
                throw new Exception($"Expected exit 2 WING-BRIEF-INVALID for depth=0, got {exit}: {outWriter}");
        });

        await RunCheck("Cli_WingBrief_HumanStdout_PassesLab01CopyLint", async () =>
        {
            var outWriter = new StringWriter();
            int exit = await Cli.RunAsync([
                "wing", "brief", "--discipline", "downwind", "--load-n", "1050",
                "--speeds-kn", "9.5,14.0,19.5", "--depth-m", "0.45", "--max-span-m", "1.10", "--area-cm2", "1060"
            ], outWriter);
            if (exit != 0) throw new Exception($"Expected exit 0, got {exit}: {outWriter}");
            string text = outWriter.ToString();
            var lint = Lab01CopyLint.CheckText(text);
            if (!lint.Passed) throw new Exception($"LAB-01 violation: {lint.Violations[0].Snippet}");
            if (!text.Contains("admitted bounds", StringComparison.OrdinalIgnoreCase))
                throw new Exception($"Expected 'admitted bounds' phrasing in stdout: {text}");
        });

        await RunCheck("Cli_WingIo_BoundedReadAndStrictJsonAndAtomicWrite", async () =>
        {
            string dir = TestTemp.NewDirectory("wing-");
            try
            {
                // 1. Missing file -> DOC-IO (exit 5)
                try
                {
                    await WingGoalSeekVerb.ReadBoundedJsonAsync(Path.Combine(dir, "missing.json"));
                    throw new Exception("Expected DOC-IO");
                }
                catch (ContractError ce) when (ce.Code == "DOC-IO" && Cli.ExitForCode(ce.Code) == 5) { }

                // 2. Oversized (> 4 MiB) -> DOC-IO (exit 5)
                string bigPath = Path.Combine(dir, "big.json");
                await File.WriteAllBytesAsync(bigPath, new byte[4_194_305]);
                try
                {
                    await WingGoalSeekVerb.ReadBoundedJsonAsync(bigPath);
                    throw new Exception("Expected DOC-IO on >4 MiB");
                }
                catch (ContractError ce) when (ce.Code == "DOC-IO" && Cli.ExitForCode(ce.Code) == 5) { }

                // 3. Duplicate key / trailing comma / MaxDepth > 16 -> WING-ARTIFACT-INVALID (exit 2)
                string dupPath = Path.Combine(dir, "dup.json");
                await File.WriteAllTextAsync(dupPath, "{\"a\":1,\"a\":2}", Encoding.UTF8);
                try
                {
                    await WingGoalSeekVerb.ReadBoundedJsonAsync(dupPath);
                    throw new Exception("Expected WING-ARTIFACT-INVALID on duplicate key");
                }
                catch (ContractError ce) when (ce.Code == "WING-ARTIFACT-INVALID" && Cli.ExitForCode(ce.Code) == 2) { }

                string deepPath = Path.Combine(dir, "deep.json");
                await File.WriteAllTextAsync(deepPath, new string('[', 20) + "1" + new string(']', 20), Encoding.UTF8);
                try
                {
                    await WingGoalSeekVerb.ReadBoundedJsonAsync(deepPath);
                    throw new Exception("Expected WING-ARTIFACT-INVALID on MaxDepth > 16");
                }
                catch (ContractError ce) when (ce.Code == "WING-ARTIFACT-INVALID" && Cli.ExitForCode(ce.Code) == 2) { }

                // 4. Atomic write round-trip
                string okPath = Path.Combine(dir, "ok.json");
                await WingGoalSeekVerb.WriteAtomicUtf8Async(okPath, "{\"schemaVersion\":1}");
                using var okDoc = await WingGoalSeekVerb.ReadBoundedJsonAsync(okPath);
                if (okDoc.RootElement.GetProperty("schemaVersion").GetInt32() != 1)
                    throw new Exception("Atomic write round-trip failed");
            }
            finally
            {
                if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
            }
        });

        await RunCheck("Cli_WingPipeline_BriefStrategizeGoalSeekExplain_DeterministicAndLab01Clean", async () =>
        {
            string dir = TestTemp.NewDirectory("wing-pipe-");
            try
            {
                string briefPath = Path.Combine(dir, "brief.json");
                string stratPath = Path.Combine(dir, "strategy.json");
                string stratOutDir = Path.Combine(dir, "strat-foils");
                string reportPath = Path.Combine(dir, "report.json");
                string report2Path = Path.Combine(dir, "report2.json");
                string paretoDir = Path.Combine(dir, "pareto");
                Directory.CreateDirectory(stratOutDir);
                Directory.CreateDirectory(paretoDir);

                var w = new StringWriter();
                int exitBrief = await Cli.RunAsync([
                    "wing", "brief", "--discipline", "downwind", "--load-n", "1050",
                    "--speeds-kn", "9.5,14.0,19.5", "--depth-m", "0.45", "--max-span-m", "1.10",
                    "--area-cm2", "1060", "--fuselage-mm", "640", "--out", briefPath, "--json"
                ], w);
                if (exitBrief != 0) throw new Exception($"wing brief failed ({exitBrief}): {w}");

                w.GetStringBuilder().Clear();
                int exitStrat = await Cli.RunAsync([
                    "wing", "strategize", "--brief", briefPath, "--candidates", "2",
                    "--out", stratPath, "--out-dir", stratOutDir, "--json"
                ], w);
                if (exitStrat != 0) throw new Exception($"wing strategize failed ({exitStrat}): {w}");
                if (Directory.GetFiles(stratOutDir, "*.foil").Length != 2)
                    throw new Exception("Expected 2 .foil files in --out-dir");

                w.GetStringBuilder().Clear();
                int exitGoal1 = await Cli.RunAsync([
                    "wing", "goal-seek", "--strategy", stratPath, "--max-evals", "8", "--seed", "42",
                    "--out", reportPath, "--out-dir", paretoDir, "--json"
                ], w);
                if (exitGoal1 != 0) throw new Exception($"wing goal-seek 1 failed ({exitGoal1}): {w}");

                w.GetStringBuilder().Clear();
                int exitGoal2 = await Cli.RunAsync([
                    "wing", "goal-seek", "--strategy", stratPath, "--max-evals", "8", "--seed", "42",
                    "--out", report2Path, "--json"
                ], w);
                if (exitGoal2 != 0) throw new Exception($"wing goal-seek 2 failed ({exitGoal2}): {w}");

                string json1 = await File.ReadAllTextAsync(reportPath, Encoding.UTF8);
                string json2 = await File.ReadAllTextAsync(report2Path, Encoding.UTF8);
                if (json1.Contains(Environment.MachineName, StringComparison.OrdinalIgnoreCase) ||
                    json1.Contains(Environment.UserName, StringComparison.OrdinalIgnoreCase) ||
                    json1.Contains(":\\", StringComparison.Ordinal))
                    throw new Exception("PROOF-PII violation: OS path/username/hostname found in report JSON");

                using var d1 = JsonDocument.Parse(json1);
                using var d2 = JsonDocument.Parse(json2);
                string term1 = d1.RootElement.GetProperty("terminationReason").GetString()!;
                string term2 = d2.RootElement.GetProperty("terminationReason").GetString()!;
                if (term1 != "completed" || term2 != "completed")
                    throw new Exception($"Expected deterministic completion on both runs, got '{term1}' vs '{term2}'");
                if (d1.RootElement.GetProperty("feasibleCount").GetInt32() < 1)
                    throw new Exception("Expected >= 1 feasible candidate");
                string hash1 = d1.RootElement.GetProperty("candidates")[0].GetProperty("sourceBlake3").GetString()!;
                string hash2 = d2.RootElement.GetProperty("candidates")[0].GetProperty("sourceBlake3").GetString()!;
                if (hash1 != hash2) throw new Exception($"Non-deterministic repeat run hash: {hash1} vs {hash2}");

                // Explain both strategy and goal-seek reports (human + json) and check Lab01CopyLint
                w.GetStringBuilder().Clear();
                int exitExpStrat = await Cli.RunAsync(["wing", "explain", stratPath], w);
                if (exitExpStrat != 0) throw new Exception($"wing explain strategy failed ({exitExpStrat}): {w}");
                if (!Lab01CopyLint.CheckText(w.ToString()).Passed)
                    throw new Exception("LAB-01 violation in explain strategy stdout");

                w.GetStringBuilder().Clear();
                int exitExpReport = await Cli.RunAsync(["wing", "explain", reportPath], w);
                if (exitExpReport != 0) throw new Exception($"wing explain report failed ({exitExpReport}): {w}");
                string explainText = w.ToString();
                if (!Lab01CopyLint.CheckText(explainText).Passed)
                    throw new Exception($"LAB-01 violation in explain report stdout: {explainText}");
                if (!explainText.Contains("Tier2UnverifiedFor3dRans", StringComparison.Ordinal) &&
                    !explainText.Contains("3D RANS", StringComparison.Ordinal))
                    throw new Exception("Missing 3D RANS disclaimer in explain output");
            }
            finally
            {
                if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
            }
        });

        await RunCheck("Cli_WingGoalSeek_22Kn_FailsClosedOptSectionDragMissing", async () =>
        {
            var w = new StringWriter();
            int exit = await Cli.RunAsync([
                "wing", "goal-seek", "--discipline", "downwind", "--load-n", "1050",
                "--speeds-kn", "9.5,14.0,22.0", "--depth-m", "0.45", "--max-span-m", "1.10",
                "--area-cm2", "1060", "--candidates", "2", "--max-evals", "2", "--seed", "42", "--json"
            ], w);
            if (exit != 0) throw new Exception($"Expected exit 0 with infeasible report, got {exit}: {w}");
            using var doc = JsonDocument.Parse(w.ToString());
            if (doc.RootElement.GetProperty("feasibleCount").GetInt32() != 0)
                throw new Exception("Expected feasibleCount == 0 at 22.0 kn");
            bool allMissing = doc.RootElement.GetProperty("candidates").EnumerateArray()
                .All(c => c.GetProperty("refusalCode").GetString() == "OPT-SECTION-DRAG-MISSING");
            if (!allMissing) throw new Exception("Expected OPT-SECTION-DRAG-MISSING refusal on 22.0 kn");
        });

        // A person's own sentence on the command line: the wing of the words is written, holds the stated sizes, and says what it is and cannot do.
        foreach (var (name, words, ellipse, gull) in new[]
        {
            ("TheEllipse", "I want a sheared ellipse with a straight trailing edge and a round tip.", true, false),
            ("TheGull", "On the gull go with 5%.", false, true),
            ("Both", "A sheared ellipse with a straight trailing edge, a round tip and a 5 percent gull.", true, true),
            ("RoundedTipsAndAStraightTrailingEdge", "Rounded tips and a straight trailing edge.", true, false)
        })
            await RunCheck("Cli_WingWords_" + name, async () =>
            {
                string dir = TestTemp.NewDirectory("wing-words-");
                try
                {
                    var w = new StringWriter();
                    int exit = await Cli.RunAsync(["wing", "goal-seek", "--discipline", "surf", "--out-dir", dir,
                        "--prompt", "surf, 90 kg rider, 22 °C sea water, 10 to 20 kn, area 800 cm2, span under 890 mm. " + words], w);
                    string said = w.ToString(), slug = ellipse ? "sheared-ellipse-carve" : "surf-droop-carve", file = Path.Combine(dir, slug + ".foil");
                    if (exit != 0 || !File.Exists(file)) throw new Exception($"The wing of the words is not written ({exit}): {said}");
                    byte[] source = await File.ReadAllBytesAsync(file);
                    var size = WingEstimates.From(source, "check", 0);
                    var arch = WingArch.Of(source);
                    if (!(size.OverallSpanMeters < 0.89) || Math.Abs(size.AreaSquareMeters - 0.08) > 1e-4 || Math.Abs(arch.CrestShare - (gull ? 0.05 : 0)) > 5e-4)
                        throw new Exception($"Not the words: {size} {arch}");
                    if (ellipse && !(Math.Abs(size.TipChordBeforeRoundingMeters / size.RootChordMeters - 0.11) < 1e-3 && TipCornerState.Of(source) is { LeadingRadiusMeters: > 0.005, TrailingRadiusMeters: > 0.002 }))
                        throw new Exception($"No round, tapered tip: {size}");
                    string own = said[said.IndexOf($"({slug})", StringComparison.Ordinal)..];
                    foreach (string line in new[] { "  Your words chose this shape.", "  Area 800 cm2, span 889 mm, ", gull ? "  Gull: the leading edge stands highest 5.0 % of the half span (22 mm) above the root" : "  Drooped tips: the leading edge of the tip stands 8.0 %", "  The front wing alone carries 883 N from 9." })
                        if (!own.Contains(line, StringComparison.Ordinal)) throw new Exception($"Missing '{line}': {said}");
                }
                finally { Directory.Delete(dir, recursive: true); }
            });

        // Stated heights: what is read stands before the wings, each wing has them, and heights that are not clear build none (FR-369).
        await RunCheck("Cli_WingHeights_AreReadBuiltAndMeasured", async () =>
        {
            string dir = TestTemp.NewDirectory("wing-heights-");
            try
            {
                async Task<(int Exit, string Said)> Say(string words)
                {
                    var w = new StringWriter();
                    int exit = await Cli.RunAsync(["wing", "goal-seek", "--discipline", "surf", "--out-dir", dir, "--prompt", "surf, 90 kg rider, 22 °C sea water, 10 to 20 kn, area 800 cm2, span under 890 mm. " + words], w);
                    return (exit, w.ToString());
                }
                var unclear = await Say("A gull with its crest 3 % high at 40 %, a trough at 75 %.");
                if (unclear.Exit != 2 || !unclear.Said.Contains("You gave no height for the trough at 75 %.", StringComparison.Ordinal) || Directory.GetFiles(dir).Length != 0) throw new Exception("Unclear heights: " + unclear);
                var (exit, said) = await Say("Gull with its crest 20 mm high at 180 mm from the root and the tips 4 % below the root.");
                int read = said.IndexOf("Heights read: root 0, crest +20 mm at 180 mm, tip -4 %. A smooth curve, level at the root.", StringComparison.Ordinal), rank = said.IndexOf("Rank |", StringComparison.Ordinal);
                const string met = "  Your heights are met: asked +4.5 % (+20.0 mm) at 40.5 % (180 mm), got +4.5 % (+20.0 mm) at 40.5 % (180 mm); asked -4.0 % (-17.8 mm) at the tip, got -4.0 % (-17.8 mm).";
                if (exit != 0 || read < 0 || read > rank || said.Split(met).Length != 4) throw new Exception($"Heights ({exit}): {said}");
                foreach (string file in Directory.GetFiles(dir, "*.foil"))
                    if (Math.Abs(WingArch.Of(await File.ReadAllBytesAsync(file)).TipShare + 0.04) > 1e-6) throw new Exception("Not the heights: " + file);
            }
            finally { Directory.Delete(dir, recursive: true); }
        });

        // The same words, typed or from a stored brief, give the same wing to the byte, with the sizes that they state.
        await RunCheck("Cli_WingBriefFile_GivesTheWingOfItsWords", async () =>
        {
            string dir = TestTemp.NewDirectory("wing-brief-file-");
            try
            {
                string[] said = ["--discipline", "surf", "--prompt", "surf, 90 kg rider, 22 °C sea water, 10 to 20 kn, area 800 cm2, span under 890 mm, rounded tips. An ellipse."];
                async Task<byte[]> Wing(string folder, params string[] args)
                {
                    var w = new StringWriter();
                    int exit = await Cli.RunAsync(["wing", "goal-seek", "--out-dir", Path.Combine(dir, folder), .. args], w);
                    string file = Path.Combine(dir, folder, "sheared-ellipse-carve.foil");
                    if (exit != 0 || !File.Exists(file)) throw new Exception($"{folder}: no ellipse ({exit}): {w}");
                    var size = WingEstimates.From(await File.ReadAllBytesAsync(file), "check", 0);
                    if (Math.Abs(size.AreaSquareMeters * 1e4 - 800) >= 0.5 || !(size.OverallSpanMeters < 0.89)) throw new Exception($"{folder}: {size.AreaSquareMeters * 1e4:0.0} cm2, {size.OverallSpanMeters * 1000:0.0} mm");
                    return await File.ReadAllBytesAsync(file);
                }
                string brief = Path.Combine(dir, "brief.json");
                var made = new StringWriter();
                if (await Cli.RunAsync(["wing", "brief", "--out", brief, .. said], made) != 0) throw new Exception($"no brief: {made}");
                byte[] typed = await Wing("typed", said), stored = await Wing("stored", "--brief", brief);
                if (!typed.AsSpan().SequenceEqual(stored)) throw new Exception("The stored brief gives another wing than its words.");
            }
            finally { Directory.Delete(dir, recursive: true); }
        });

        await RunCheck("Cli_WingGoalSeek_UnfreezeThickness_RequiresAndEnforcesStiffness", async () =>
        {
            var w = new StringWriter();
            int exitFail = await Cli.RunAsync([
                "wing", "goal-seek", "--discipline", "downwind", "--load-n", "1050",
                "--speeds-kn", "9.5,14.0,19.5", "--unfreeze-thickness", "--json"
            ], w);
            if (exitFail != 2 || !w.ToString().Contains("WING-STIFFNESS-REQUIRED", StringComparison.Ordinal))
                throw new Exception($"Expected exit 2 WING-STIFFNESS-REQUIRED, got {exitFail}: {w}");

            w.GetStringBuilder().Clear();
            int exitOk = await Cli.RunAsync([
                "wing", "goal-seek", "--discipline", "downwind", "--load-n", "1050",
                "--speeds-kn", "9.5,14.0,19.5", "--depth-m", "0.45", "--max-span-m", "1.10", "--area-cm2", "1060",
                "--candidates", "2", "--max-evals", "3", "--unfreeze-thickness", "--max-deflection-pct", "15.0", "--json"
            ], w);
            if (exitOk != 0) throw new Exception($"Expected exit 0 with stiffness gate, got {exitOk}: {w}");
        });

        await RunCheck("Cli_WingExplain_TamperedChunksRejectedAndByokPreviewWithStore", async () =>
        {
            string dir = TestTemp.NewDirectory("wing-tamper-");
            string storeDir = TestTemp.NewDirectory("wing-store-");
            try
            {
                string stratPath = Path.Combine(dir, "strategy.json");
                var w = new StringWriter();
                int exitStrat = await Cli.RunAsync([
                    "wing", "strategize", "--discipline", "downwind", "--load-n", "1050",
                    "--speeds-kn", "9.5,14.0,19.5", "--candidates", "2", "--out", stratPath, "--json"
                ], w);
                if (exitStrat != 0) throw new Exception($"strategize failed: {w}");

                // Tamper one chunk byte -> WING-ARTIFACT-TAMPERED (exit 2)
                string raw = await File.ReadAllTextAsync(stratPath, Encoding.UTF8);
                var node = System.Text.Json.Nodes.JsonNode.Parse(raw)!.AsObject();
                var chunks = node["candidates"]![0]!["foilDslBase64Chunks"]!.AsArray();
                string firstChunk = chunks[0]!.GetValue<string>();
                string badChunk = (firstChunk[0] == 'A' ? 'B' : 'A') + firstChunk[1..];
                chunks[0] = badChunk;
                string tamperedPath = Path.Combine(dir, "tampered.json");
                await File.WriteAllTextAsync(tamperedPath, node.ToJsonString(), new UTF8Encoding(false));

                w.GetStringBuilder().Clear();
                int exitTamper = await Cli.RunAsync(["wing", "explain", tamperedPath, "--json"], w);
                if (exitTamper != 2 || !w.ToString().Contains("WING-ARTIFACT-TAMPERED", StringComparison.Ordinal))
                    throw new Exception($"Expected exit 2 WING-ARTIFACT-TAMPERED, got {exitTamper}: {w}");

                // Stateless --byok preview with --store <dir> and PII redaction
                w.GetStringBuilder().Clear();
                int exitPreview = await Cli.RunAsync([
                    "wing", "strategize", "--discipline", "downwind", "--load-n", "1050",
                    "--speeds-kn", "9.5,14.0,19.5", "--byok", "--prompt", $"Wing for {Environment.UserName} on {Environment.MachineName}",
                    "--store", storeDir, "--json"
                ], w);
                if (exitPreview != 0) throw new Exception($"BYOK preview failed ({exitPreview}): {w}");
                string previewOut = w.ToString();
                if (!previewOut.Contains("payloadSha256", StringComparison.Ordinal) ||
                    !previewOut.Contains("previewOnly", StringComparison.Ordinal))
                    throw new Exception($"Missing preview fields: {previewOut}");
                if (Environment.UserName.Length >= 3 && previewOut.Contains(Environment.UserName, StringComparison.OrdinalIgnoreCase))
                    throw new Exception("Username leaked in BYOK preview");
                if (Environment.MachineName.Length >= 3 && previewOut.Contains(Environment.MachineName, StringComparison.OrdinalIgnoreCase))
                    throw new Exception("Hostname leaked in BYOK preview");

                // Confirmed BYOK without key in isolated --store -> explicit refusal/fallback disclosure (AI-01)
                using var prevDoc = JsonDocument.Parse(previewOut);
                string sha = prevDoc.RootElement.GetProperty("payloadSha256").GetString()!;
                w.GetStringBuilder().Clear();
                int exitByokFallback = await Cli.RunAsync([
                    "wing", "strategize", "--discipline", "downwind", "--load-n", "1050",
                    "--speeds-kn", "9.5,14.0,19.5", "--candidates", "2",
                    "--byok", "--prompt", "Downwind glide wing", "--confirm-payload-sha256", sha,
                    "--store", storeDir, "--json"
                ], w);
                if (exitByokFallback != 0) throw new Exception($"BYOK fallback failed ({exitByokFallback}): {w}");
                using var fbDoc = JsonDocument.Parse(w.ToString());
                if (!fbDoc.RootElement.GetProperty("fallbackDisclosed").GetBoolean())
                    throw new Exception("Expected fallbackDisclosed == true when BYOK has no key/eval");
                if (string.IsNullOrWhiteSpace(fbDoc.RootElement.GetProperty("fallbackReason").GetString()))
                    throw new Exception("Expected non-empty fallbackReason");

                // LEX-D slug check + IO-A zero temp file on non-existent target directory
                if (WingReportModels.IsValidSlug("../evil") || !WingReportModels.IsValidSlug("elliptical-gull-glide"))
                    throw new Exception("LEX-D slug check failed");
                try
                {
                    await WingGoalSeekVerb.WriteAtomicUtf8Async(Path.Combine(dir, "missing-sub", "out.json"), "{}");
                    throw new Exception("Expected DOC-IO for missing directory");
                }
                catch (ContractError ce) when (ce.Code == "DOC-IO" && Cli.ExitForCode(ce.Code) == 5) { }
                if (Directory.GetFiles(dir, "*.tmp").Length != 0)
                    throw new Exception("Leftover .tmp file after IO failure");
            }
            finally
            {
                if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
                if (Directory.Exists(storeDir)) Directory.Delete(storeDir, recursive: true);
            }
        });

        await RunCheck("Cli_WingGoalSeek_CancellationToken_Exits130Cleanly", async () =>
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(50));
            var w = new StringWriter();
            int exit = await Cli.RunAsync([
                "wing", "goal-seek", "--discipline", "downwind", "--load-n", "1050",
                "--speeds-kn", "9.5,14.0,19.5", "--candidates", "2", "--max-evals", "50", "--json"
            ], w, cts.Token);
            if (exit != 130 || !w.ToString().Contains("DOC-CANCELLED", StringComparison.Ordinal))
                throw new Exception($"Expected exit 130 DOC-CANCELLED, got {exit}: {w}");
        });

        return failures;
    }
}
