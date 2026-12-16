using System.Text.Json;
using System.Text.Json.Nodes;
using CfdWorkbench.Analysis.CfdRun;
using CfdWorkbench.Cli;

internal static class SolverTimeCliTests
{
    internal static async Task<int> RunAsync()
    {
        string root = TestTemp.NewDirectory("solver-time-");
        int failures = 0;
        try
        {
            // S1-S5. Read the actual contract examples so drift fails at the CLI.
            string[] examples = File.ReadAllText("docs/design/solver-time.md").Split("```json");
            string machine = Path.Combine(root, "current machine.json");
            string profile = Path.Combine(root, "measurements.json");
            string current = examples[1].Split("```")[0].Trim();
            string packet = examples[2].Split("```")[0].Trim();
            File.WriteAllText(machine, current);
            File.WriteAllText(profile, packet);
            string[] request = ["solver-time", "select", "--machine", machine, "--task", "cylinder",
                "--recipe", "re10-v1", "--cells", "2048", "--threads", "1"];
            string[] measured = [.. request, "--profile", profile];

            await Check("Capability_ExplicitSnapshotOnly", async () =>
            {
                var result = await Json(request);
                Require(result.GetProperty("status").GetString() == "uncalibrated" &&
                    result.GetProperty("recommended").GetString() == "foam-cpu" &&
                    result.GetProperty("fastest").ValueKind == JsonValueKind.Null &&
                    result.GetProperty("timings").GetArrayLength() == 0, "No evidence means no elapsed time");
            });
            await Check("Golden_TextAndJsonAgree", async () =>
            {
                var result = await Json(measured);
                var timing = result.GetProperty("timings").EnumerateArray().Single();
                Require(result.GetProperty("status").GetString() == "measured" &&
                    result.GetProperty("recommended").GetString() == "foam-cpu" &&
                    result.GetProperty("fastest").GetString() == "foam-cpu" &&
                    timing.GetProperty("samples").GetInt32() == 5 &&
                    timing.GetProperty("medianSeconds").GetDouble() == 1.02 &&
                    timing.GetProperty("minSeconds").GetDouble() == 1 &&
                    timing.GetProperty("maxSeconds").GetDouble() == 1.04, "Golden decision or units changed");
                string text = await Invoke(measured, 0);
                foreach (string field in new[] { "status", "recommended", "fastest", "reason", "recovery", "scope" })
                    Require(text.Contains(result.GetProperty(field).GetString()!), field + " differs");
                foreach (string piece in new[] { "1.020 s", "1.000", "1.040", "5 samples", "warm-up", "WSL", "foam-gpu" })
                    Require(text.Contains(piece), "Text missing " + piece);
            });
            await Check("SolverDefault_AnyMatchesOmission", async () =>
            {
                string[] explicitAny = [.. measured, "--solver", "any"];
                var implicitResult = JsonNode.Parse((await Json(measured)).GetRawText())!.AsObject();
                var explicitResult = JsonNode.Parse((await Json(explicitAny)).GetRawText())!.AsObject();
                Require(implicitResult.Remove("selectionMs") && explicitResult.Remove("selectionMs") &&
                    JsonNode.DeepEquals(implicitResult, explicitResult), "Default solver changed the JSON decision");
                static IEnumerable<string> DecisionLines(string text) =>
                    text.Split('\n').Where(line => !line.StartsWith("Selection took ", StringComparison.Ordinal));
                Require(DecisionLines(await Invoke(measured, 0)).SequenceEqual(DecisionLines(await Invoke(explicitAny, 0))),
                    "Default solver changed the text decision");
            });
            await Check("SolverConstraint_ValidatesFlagsAndFallback", async () =>
            {
                foreach (string[] invalid in new string[][] { ["--solver"], ["--solver", " "],
                    ["--solver", "SU2"], ["--solver", "gpu"], ["--solver", "any", "--solver", "any"] })
                {
                    var refusal = await Json([.. request, .. invalid], 2);
                    Require(refusal.GetProperty("code").GetString() == "SOLVER-TIME-REQUEST", "Wrong solver error");
                }
                var su2 = await Json([.. request, "--solver", "su2"]);
                Require(su2.GetProperty("recommended").ValueKind == JsonValueKind.Null &&
                    su2.GetProperty("comparedRoutes").GetArrayLength() == 0, "Wrong family fallback");
                var foam = await Json([.. request, "--solver", "openfoam"]);
                Require(foam.GetProperty("recommended").GetString() == "foam-cpu", "Missing CPU fallback");
            });
            await Check("Stale_BuildNotTransferred", async () =>
            {
                File.WriteAllText(machine, current.Replace(new string('a', 64), new string('b', 64)));
                try
                {
                    var result = await Json(measured);
                    Require(result.GetProperty("status").GetString() == "uncalibrated" &&
                        result.ToString().Contains("build"), "Build mismatch lost");
                }
                finally { File.WriteAllText(machine, current); }
            });
            await Check("FastestGpu_AdvisesCpuBelowThreshold", async () =>
            {
                var campaign = JsonNode.Parse(packet)!;
                var snapshot = campaign["machine"]!;
                snapshot["gpu"] = JsonNode.Parse("""{"name":"Fixture","driver":"591","compute":"12","vramMiB":4096,"freeVramMiB":2048}""");
                var series = campaign["series"]!.AsArray();
                foreach (var (route, witness, ms) in new[] { ("su2-cpu", "su2-cpu", 960), ("su2-gpu", "su2-cuda", 810) })
                {
                    snapshot["builds"]![route] = new string('b', 64);
                    var arm = series[0]!.DeepClone();
                    arm["route"] = route;
                    arm["vramMiB"] = route == "su2-gpu" ? 2048 : 0;
                    foreach (var item in arm["attempts"]!.AsArray())
                    {
                        item!["witness"] = witness;
                        item["wallMs"] = ms;
                    }
                    series.Add(arm);
                }
                File.WriteAllText(machine, snapshot.ToJsonString());
                File.WriteAllText(profile, campaign.ToJsonString());
                try
                {
                    var result = await Json(measured);
                    Require(result.GetProperty("recommended").GetString() == "su2-cpu" &&
                        result.GetProperty("fastest").GetString() == "su2-gpu" &&
                        result.GetProperty("selectionMs").GetDouble() >= 0, "Threshold advice or time missing");
                    string text = await Invoke(measured, 0);
                    Require(text.Contains("Recommended su2-cpu") && text.Contains("Fastest measured su2-gpu") &&
                        text.Contains(result.GetProperty("reason").GetString()!), "Threshold advice differs");
                    string[] constrained = [.. measured, "--solver", "su2"];
                    var su2 = await Json(constrained);
                    string su2Text = await Invoke(constrained, 0);
                    Require(su2.GetProperty("requiredSolver").GetString() == "su2" &&
                        su2.GetProperty("comparedRoutes").EnumerateArray().Select(v => v.GetString()).SequenceEqual(["su2-gpu", "su2-cpu"]) &&
                        su2.GetProperty("timings").GetArrayLength() == 2 && !su2Text.Contains("foam-cpu median") &&
                        su2Text.Contains("Required solver su2") && su2Text.Contains("Compared routes su2-gpu, su2-cpu") &&
                        su2Text.Contains(su2.GetProperty("nativeControl").GetString()!), "Control-only role or comparison differs");
                    var foam = await Json([.. measured, "--solver", "openfoam"]);
                    Require(foam.GetProperty("recommended").GetString() == "foam-cpu" &&
                        foam.GetProperty("comparedRoutes").EnumerateArray().Single().GetString() == "foam-cpu" &&
                        foam.GetProperty("nativeControl").ValueKind == JsonValueKind.Null, "OpenFOAM scope leaked another solver");
                }
                finally
                {
                    File.WriteAllText(machine, current);
                    File.WriteAllText(profile, packet);
                }
            });
            await Check("Unsupported_PhysicsUnavailable", async () =>
            {
                var result = await Json([.. measured.Select(x => x == "cylinder" ? "free-surface" : x)]);
                Require(result.GetProperty("status").GetString() == "unavailable" &&
                    result.GetProperty("recommended").ValueKind == JsonValueKind.Null &&
                    result.GetProperty("reason").GetString()!.Contains("interIsoFoam"), "Wrong physics");
            });
            await Check("Arguments_RejectInvalidOrRepeated", async () =>
            {
                foreach (string[] invalid in new string[][] { request[..^1], [.. request, "--threads", "2"],
                    [.. request, "--run"], [.. request, "--json"], [.. request[..^1], "0"] })
                    await Json(invalid, 2);
            });
            await Check("Files_RejectMalformedOversizeMissingAndCancellation", async () =>
            {
                File.WriteAllText(profile, "{");
                await Json(measured, 2);
                File.WriteAllBytes(profile, new byte[1_048_577]);
                await Json(measured, 4);
                File.Delete(profile);
                await Json(measured, 5);
                await Invoke([.. request, "--json"], 130, new CancellationToken(true));
            });
            await Check("Untrusted_NeverLaunchOrEcho", async () =>
            {
                Require(RealSolverGuard.Armed, "CLI harness guard disabled");
                File.WriteAllText(profile, packet.Insert(1, "\"command\":\"private-token\","));
                string refusal = await Invoke([.. measured, "--json"], 2);
                Require(!refusal.Contains("private-token") && !refusal.Contains(root), "Input leaked");
                foreach (string folder in new[] { "src/CfdWorkbench.Core/SolverTime", "src/CfdWorkbench.Cli/SolverTime" })
                {
                    string[] sources = Directory.GetFiles(folder, "*.cs", SearchOption.AllDirectories);
                    Require(sources.Length > 0, "No source scanned");
                    foreach (string source in sources)
                    {
                        string code = File.ReadAllText(source);
                        foreach (string forbidden in new[] { "Process", "CfdWorkbench.Analysis", "CfdRun", "DllImport", "LibraryImport" })
                            Require(!code.Contains(forbidden), "Launch dependency: " + forbidden);
                    }
                }
            });
        }
        finally { Directory.Delete(root, true); }
        return failures;

        async Task Check(string name, Func<Task> body)
        {
            try { await body(); Console.WriteLine("PASS Cli_SolverTime_" + name); }
            catch (Exception error) { failures++; Console.WriteLine($"FAIL Cli_SolverTime_{name} {error.Message}"); }
        }
    }

    private static async Task<JsonElement> Json(string[] args, int exit = 0)
    {
        using var doc = JsonDocument.Parse(await Invoke([.. args, "--json"], exit));
        if (exit != 0) Require(doc.RootElement.GetProperty("code").GetString()!.StartsWith("SOLVER-TIME-"), "Missing stable refusal");
        return doc.RootElement.Clone();
    }

    private static async Task<string> Invoke(string[] args, int exit, CancellationToken token = default)
    {
        var output = new StringWriter();
        int actual = await Cli.RunAsync(args, output, token);
        Require(actual == exit, $"Expected exit {exit}, got {actual}");
        return output.ToString();
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
