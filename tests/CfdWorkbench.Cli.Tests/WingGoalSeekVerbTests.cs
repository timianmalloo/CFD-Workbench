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
                if (Math.Abs(t0.GetProperty("dynamicPressurePa").GetDouble() - 12253.21) > 1.0)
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

        return failures;
    }
}
