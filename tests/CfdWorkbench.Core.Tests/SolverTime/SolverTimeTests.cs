using System.Text;
using System.Text.Json.Nodes;
using CfdWorkbench.Core.SolverTime;
using static CfdWorkbench.Core.Tests.IdentityTests;

namespace CfdWorkbench.Core.Tests;

internal static class SolverTimeTests
{
    private static readonly Workload Cylinder = new("cylinder", "re10-v1", 2048, 1);

    internal static void Run()
    {
        Check("SolverTime_RequiredSu2_SeparatesAgreementFromRanking", () =>
        {
            foreach (var (cpuMs, expected) in new[] { (1190, "su2-cpu"), (1200, "su2-gpu") })
            {
                var packet = Campaign(("foam-cpu", 500), ("su2-cpu", cpuMs), ("su2-gpu", 1000));
                Equal("foam-cpu", Replay(packet).Recommended);
                var result = Replay(packet, "su2");
                Equal("su2", result.RequiredSolver);
                Equal("measured", result.Status);
                Equal("su2-gpu", result.Fastest);
                Equal(expected, result.Recommended);
                Equal("su2-gpu,su2-cpu", string.Join(",", result.ComparedRoutes));
                Equal(true, result.NativeControl?.Contains("foam-cpu"));
                Equal(false, result.Reason.Contains("native", StringComparison.OrdinalIgnoreCase));
            }
        });
        Check("SolverTime_RequiredSu2_BlocksFailedOrStaleNativeAndPairedControls", () =>
        {
            foreach (string control in new[] { "foam-cpu", "su2-cpu" })
            {
                var packet = Campaign(("foam-cpu", 2000), ("su2-cpu", 1500), ("su2-gpu", 1000));
                var current = packet["machine"]!.DeepClone();
                current["builds"]![control] = new string('b', 64);
                var stale = Choose(current, packet, solver: "su2");
                Equal("uncalibrated", stale.Status);
                Equal("su2-cpu", stale.Recommended);
                Equal(null, stale.Fastest);
                Equal(0, stale.Timings.Count);

                int index = control == "foam-cpu" ? 0 : 1;
                var attempt = packet["series"]![index]!["attempts"]![0]!;
                attempt["status"] = "failed";
                var failed = Replay(packet, "su2");
                Equal(control == "foam-cpu" ? "uncalibrated" : "unavailable", failed.Status);
                Equal(control == "foam-cpu" ? "su2-cpu" : null, failed.Recommended);
                Equal(null, failed.Fastest);
                Equal(false, failed.ComparedRoutes.Any());
                Equal(true, failed.Exclusions.ContainsKey("su2-gpu"));
            }
        });
        Check("SolverTime_RequiredSu2_AmbiguityRetainsSu2Cpu", () =>
        {
            var packet = Campaign(("foam-cpu", 500), ("su2-cpu", 1100), ("su2-gpu", 1000));
            packet["series"]![2]!["attempts"]![5]!["wallMs"] = 1100;
            var result = Replay(packet, "su2");
            Equal("inconclusive", result.Status);
            Equal("su2-cpu", result.Recommended);
            Equal("su2-gpu", result.Fastest);
            Equal(true, result.Reason.Contains("overlap"));
            var noisy = Campaign(("foam-cpu", 500), ("su2-cpu", 1200), ("su2-gpu", 1000));
            noisy["series"]![1]!["attempts"]![2]!["wallMs"] = 1321;
            Equal("inconclusive", Replay(noisy, "su2").Status);
            Equal("su2-cpu", Replay(noisy, "su2").Recommended);
        });
        Check("SolverTime_RequiredOpenFoam_UsesFastestOpenFoamCpuAndNative", () =>
        {
            foreach (var (native, paired, expected) in new[] { (1200, 1400, "foam-gpu"),
                (1190, 1400, "foam-cpu"), (1450, 1190, "foam-petsc-cpu") })
            {
                var packet = Campaign(("foam-cpu", native), ("su2-cpu", 500), ("foam-petsc-cpu", paired), ("foam-gpu", 1000));
                var result = Replay(packet, "openfoam");
                Equal("su2-cpu", Replay(packet).Recommended);
                Equal(expected, result.Recommended);
                Equal("foam-gpu", result.Fastest);
                Equal(3, result.Timings.Count);
                Equal(false, result.ComparedRoutes.Contains("su2-cpu"));
                Equal(null, result.NativeControl);
            }
        });
        Check("SolverTime_RequiredSolver_NoWrongFamilyFallbackOrPhysics", () =>
        {
            var machine = Machine();
            Equal("unavailable", Choose(machine, solver: "su2").Status);
            Install(machine, "su2-cpu");
            Equal("su2-cpu", Choose(machine, solver: "su2").Recommended);
            var assembly = Choose(machine, request: Cylinder with { Task = "assembly" }, solver: "su2");
            Equal("unavailable", assembly.Status);
            Equal(true, assembly.Reason.Contains("OpenFOAM"));
            machine["builds"]!.AsObject().Remove("foam-cpu");
            Equal("unavailable", Choose(machine, solver: "openfoam").Status);
            Refuses("SOLVER-TIME-REQUEST", () => Choose(machine, solver: "other"));
        });
        Check("SolverTime_RequiredSolver_ValidatesWholePacketBeforeFiltering", () =>
        {
            var packet = Campaign(("foam-cpu", 1200), ("su2-cpu", 800), ("foam-petsc-cpu", 1000));
            Equal("su2-cpu", Replay(packet, "su2").Timings.Single().Route);
            packet["series"]![2]!["attempts"]![5]!["round"] = 4;
            Refuses("SOLVER-TIME-PROFILE", () => Replay(packet, "su2"));
        });
        Check("SolverTime_ExactThresholds_DoNotRoundAcrossPolicyBoundary", () =>
        {
            // Exact 1.20x becomes less than 1.20 if milliseconds are converted to binary64 seconds first.
            var packet = Campaign(("foam-cpu", 102), ("su2-cpu", 102), ("su2-gpu", 85));
            Equal("su2-gpu", Replay(packet).Recommended);
        });
        Check("SolverTime_DecimalSpread_ExactlyTenPercentAdmitted", () =>
        {
            var packet = Campaign(("foam-cpu", 20), ("su2-cpu", 1));
            foreach (var value in packet["series"]![1]!["attempts"]!.AsArray())
                value!["wallMs"] = value["round"]!.GetValue<int>() == 5 ? 0.33m : 0.30m;
            Equal("su2-cpu", Replay(packet).Recommended);
        });
        Check("SolverTime_GpuThreshold_RequiresBothCpuComparisons", () =>
        {
            for (int cpuMs = 1190; cpuMs <= 1201; cpuMs++)
            {
                var packet = Campaign(("foam-gpu", 1000), ("foam-petsc-cpu", cpuMs), ("foam-cpu", 1500));
                var result = Replay(packet);
                Equal("foam-gpu", result.Fastest);
                Equal(cpuMs >= 1200 ? "foam-gpu" : "foam-petsc-cpu", result.Recommended);
                Equal(3, result.Timings.Count);
                var nativeFirst = Campaign(("foam-gpu", 1000), ("foam-petsc-cpu", 1500), ("foam-cpu", cpuMs));
                Equal(cpuMs >= 1200 ? "foam-gpu" : "foam-cpu", Replay(nativeFirst).Recommended);
            }
            var fasterSu2 = Campaign(("foam-cpu", 1500), ("foam-petsc-cpu", 1300), ("su2-cpu", 1199), ("foam-gpu", 1000));
            Equal("su2-cpu", Replay(fasterSu2).Recommended);
        });
        Check("SolverTime_SpreadBoundary_NoisyCompetitorRetainsNative", () =>
        {
            var packet = Campaign(("su2-cpu", 1000), ("foam-cpu", 1500));
            var times = packet["series"]![1]!["attempts"]!;
            times[5]!["wallMs"] = 1650;
            Equal("su2-cpu", Replay(packet).Recommended);
            times[5]!["wallMs"] = 1651;
            var result = Replay(packet);
            Equal("inconclusive", result.Status);
            Equal("su2-cpu", result.Fastest);
            Equal("foam-cpu", result.Recommended);
        });
        Check("SolverTime_OverlapAndEqualMedians_StableAcrossOrder", () =>
        {
            var packet = Campaign(("su2-cpu", 1000), ("foam-cpu", 1050));
            var attempts = packet["series"]![0]!["attempts"]!;
            attempts[5]!["wallMs"] = 1050;
            Equal("inconclusive", Replay(packet).Status);
            Equal("foam-cpu", Replay(packet).Recommended);
            attempts[5]!["wallMs"] = 1049;
            Equal("su2-cpu", Replay(packet).Recommended);
            var ties = Campaign(("su2-cpu", 1000), ("foam-petsc-cpu", 1000), ("foam-cpu", 1100));
            Equal("foam-petsc-cpu", Replay(ties).Fastest);
            Equal("foam-cpu", Replay(ties).Recommended);
            var reverse = Campaign(("foam-cpu", 1100), ("foam-petsc-cpu", 1000), ("su2-cpu", 1000));
            Equal(Replay(ties).Fastest, Replay(reverse).Fastest);
        });
        Check("SolverTime_WallTime_SlowerStagingReversesSolveOnlyOrder", () =>
        {
            const int nativeSolve = 900, directSolve = 100;
            var packet = Campaign(("foam-cpu", nativeSolve + 100), ("su2-cpu", directSolve + 1000));
            Equal("foam-cpu", Replay(packet).Fastest);
            var reducedStaging = Campaign(("foam-cpu", nativeSolve + 100), ("su2-cpu", directSolve + 300));
            Equal("su2-cpu", Replay(reducedStaging).Fastest);
        });
        Check("SolverTime_Controls_RequireNativeAndOwnPairedCpu", () =>
        {
            var lone = Campaign(("su2-cpu", 10));
            lone["machine"]!["builds"]!.AsObject().Remove("foam-cpu");
            Equal("su2-cpu", Replay(lone).Recommended);
            Equal(null, Replay(lone).Fastest);
            foreach (var (cpu, gpu, wrong) in new[] { ("su2-cpu", "su2-gpu", "foam-petsc-cpu"),
                ("foam-petsc-cpu", "foam-gpu", "su2-cpu") })
            {
                var packet = Campaign(("foam-cpu", 1300), (cpu, 1200), (gpu, 1000));
                Equal(gpu, Replay(packet).Recommended);
                var invalid = Campaign(("foam-cpu", 1300), (wrong, 1200), (gpu, 1000));
                Equal(true, Replay(invalid).Exclusions[gpu].Contains(cpu));
                var control = packet["series"]![1]!["attempts"]![3]!;
                control["status"] = "disagreed";
                Equal("foam-cpu", Replay(packet).Fastest);
                Equal(1, Replay(packet).Timings.Count);
                packet["series"]![0]!["attempts"]![0]!["status"] = "failed";
                Equal("unavailable", Replay(packet).Status);
            }
        });
        Check("SolverTime_DeviceIdentity_CpuSurvivesGpuLossOrChange", () =>
        {
            var packet = Campaign(("foam-cpu", 1400), ("su2-cpu", 1200), ("su2-gpu", 1000));
            foreach (var (key, value) in new (string, JsonNode)[] { ("name", "other"), ("driver", "1"),
                ("compute", "8.0"), ("vramMiB", 4097), ("freeVramMiB", 2047) })
            {
                var current = packet["machine"]!.DeepClone();
                current["gpu"]![key] = value;
                var result = Choose(current, packet);
                Equal("su2-cpu", result.Recommended, key);
                Equal(2, result.Timings.Count);
            }
            var cpuOnly = packet["machine"]!.DeepClone();
            cpuOnly["gpu"] = null;
            Equal("su2-cpu", Choose(cpuOnly, packet).Fastest);
            var changed = packet["machine"]!.DeepClone();
            changed["builds"]!["su2-gpu"] = new string('b', 64);
            Equal("su2-cpu", Choose(changed, packet).Fastest);
        });
        Check("SolverTime_ResourcesAndMesh_RejectFastMismatches", () =>
        {
            var packet = Campaign(("foam-cpu", 1400), ("su2-cpu", 1200), ("su2-gpu", 1));
            var current = packet["machine"]!.DeepClone();
            var gpu = packet["series"]![2]!;
            gpu["vramMiB"] = 2047;
            Refuses("SOLVER-TIME-PROFILE", () => Replay(packet));
            gpu["vramMiB"] = 2048;
            gpu["cells"] = 8192;
            Equal("su2-cpu", Replay(packet).Fastest);
            gpu["cells"] = 2048;
            packet["machine"]!["gpu"]!["freeVramMiB"] = 2047;
            Equal("su2-cpu", Choose(current, packet).Fastest);
            packet["machine"]!["freeRamMiB"] = 2047;
            Equal("unavailable", Choose(current, packet).Status);
            packet["machine"]!["freeRamMiB"] = 2048;
            packet["series"]![1]!["ramMiB"] = 2049;
            Equal("foam-cpu", Choose(current, packet).Fastest);
            current["freeRamMiB"] = 2047;
            Equal("unavailable", Choose(current, packet).Status);
        });
        // S2 and S3. Foreign snapshots do not provide timings, even if the case matches.
        Check("SolverTime_ForeignFailure_UsesLocalFallbackOnly", () =>
        {
            var packet = Example(2);
            packet["series"]![0]!["attempts"]![0]!["status"] = "failed";
            Equal("unavailable", Choose(Machine(), packet).Status);
            foreach (string key in new[] { "arch", "build" })
            {
                var current = Machine();
                if (key == "arch") current["arch"] = "arm64";
                else current["builds"]!["foam-cpu"] = new string('b', 64);
                var result = Choose(current, packet);
                Equal("uncalibrated", result.Status);
                Equal("foam-cpu", result.Recommended);
                Equal(null, result.Fastest);
                Equal(0, result.Timings.Count);
                Equal(true, result.Reason.Contains(key, StringComparison.OrdinalIgnoreCase));
                current["freeRamMiB"] = 2047;
                Equal("unavailable", Choose(current, packet).Status);
            }
        });
        Check("SolverTime_ForeignCapacity_CannotVetoLocalBudget", () =>
        {
            var packet = Example(2);
            packet["machine"]!["freeRamMiB"] = 2047;
            var current = Machine();
            Equal("unavailable", Choose(current, packet).Status);
            current["arch"] = "arm64";
            var result = Choose(current, packet);
            Equal("uncalibrated", result.Status);
            Equal("foam-cpu", result.Recommended);
            Equal(null, result.Fastest);
            Equal(true, result.Reason.Contains("Architecture"));
        });
        Check("SolverTime_Identity_RejectsStaleAndUnknownFacts", () =>
        {
            var packet = Example(2);
            foreach (var (key, value) in new (string, JsonNode)[] { ("arch", "arm64"), ("threads", 7),
                ("cpu", "other"), ("power", "dc"), ("ramMiB", 8193) })
            {
                var current = Machine();
                current[key] = value;
                var result = Choose(current, packet);
                Equal(null, result.Fastest);
                Equal(true, result.Reason.Contains(key, StringComparison.OrdinalIgnoreCase), key);
            }
            var changed = Machine();
            changed["builds"]!["foam-cpu"] = new string('b', 64);
            Equal(true, Choose(changed, packet).Reason.Contains("build"));
            var unknown = Machine();
            unknown["power"] = "unknown";
            packet["machine"]!["power"] = "unknown";
            Equal(null, Choose(unknown, packet).Fastest);
        });
        Check("SolverTime_Golden_UsesFiveTimedPassesOnly", () =>
        {
            var packet = Example(2);
            var decision = Choose(Machine(), packet);
            var timing = decision.Timings.Single();
            Equal("measured", decision.Status);
            Equal("foam-cpu", decision.Fastest);
            Equal("foam-cpu", decision.Recommended);
            Equal(5, timing.Samples);
            Equal(1.02m, timing.MedianSeconds);
            Equal(1.0m, timing.MinSeconds);
            Equal(1.04m, timing.MaxSeconds);
            Equal(40m / 1020, timing.Spread);
            var attempts = packet["series"]![0]!["attempts"]!.AsArray();
            var shuffled = new JsonArray(attempts.Reverse().Select(a => a!.DeepClone()).ToArray());
            packet["series"]![0]!["attempts"] = shuffled;
            Equal(timing, Choose(Machine(), packet).Timings.Single());
        });
        Check("SolverTime_Profile_RejectsInvalidShapeVersionAndDuplicates", () =>
        {
            string good = Example(2).ToJsonString();
            foreach (string bad in new[] { "", "null", "{}", good.Replace("solver-time/1", "solver-time/2"),
                good.Replace("machine/1", "machine/3"), good.Replace("\"series\":[", "\"series\":[null,"),
                good.Replace("\"attempts\":[", "\"attempts\":[null,"), good.Replace("\"round\":1", "\"round\":0"),
                good.Replace("\"round\":1", "\"round\":6"), good.Replace("1210.1", "null"),
                good.Replace("1210.1", "1e900"), good.Replace("1210.1", "0"), good.Replace("1210.1", "-1"),
                good.Replace("1210.1", "1,\"wallMs\":2"), good.Replace("pass", "maybe"),
                good.Replace("native", "bash/run"), good.Replace("\"cells\":2048", "\"cells\":0"),
                good.Replace("\"vramMiB\":0", "\"vramMiB\":1"), good.Replace("\"ramMiB\":2048", "\"ramMiB\":1") })
                Refuses("SOLVER-TIME-PROFILE", () => SolverSelector.Select(Cylinder, Encoding.UTF8.GetBytes(Machine().ToJsonString()),
                    Encoding.UTF8.GetBytes(bad)));
            var packet = Example(2);
            var series = packet["series"]!.AsArray();
            series.Add(series[0]!.DeepClone());
            Refuses("SOLVER-TIME-PROFILE", () => Choose(Machine(), packet));
        });
        Check("SolverTime_CaseMismatch_NoTimeTransfer", () =>
        {
            var packet = Example(2);
            foreach (var work in new[] { Cylinder with { Task = "wing" }, Cylinder with { Cells = 8192 },
                Cylinder with { Recipe = "unknown" }, Cylinder with { Threads = 2 } })
                Equal(null, Choose(Machine(), packet, work).Fastest);
            foreach (string task in new[] { "wing", "section", "assembly" })
            {
                var work = new Workload(task, "study-v1", 100000, 4);
                var series = packet["series"]![0]!;
                series["task"] = task;
                series["recipe"] = work.Recipe;
                series["cells"] = work.Cells;
                series["threads"] = work.Threads;
                Equal("foam-cpu", Choose(Machine(), packet, work).Fastest);
                Equal("unavailable", Choose(Machine(), packet, work with { Threads = 3 }).Status);
                Equal("unavailable", Choose(Machine(), packet, work with { Recipe = "study-v2" }).Status);
            }
        });
        Check("SolverTime_Failures_NeverFallbackToFailedCase", () =>
        {
            foreach (string status in new[] { "failed", "diverged", "unverified", "disagreed", "timeout", "interrupted" })
            foreach (int round in new[] { 0, 5 })
            {
                var packet = Example(2);
                var attempt = packet["series"]![0]!["attempts"]![round]!;
                attempt["status"] = status;
                attempt["wallMs"] = null;
                attempt["witness"] = "none";
                var result = Choose(Machine(), packet);
                Equal("unavailable", result.Status);
                Equal(null, result.Recommended);
                Equal(true, result.Exclusions["foam-cpu"].Contains(status));
            }
        });
        Check("SolverTime_IncompleteOrWrongWitness_NoTiming", () =>
        {
            for (int round = 0; round <= 5; round++)
            {
                var packet = Example(2);
                var attempts = packet["series"]![0]!["attempts"]!.AsArray();
                attempts[round]!["witness"] = "su2-cpu";
                Equal(true, Choose(Machine(), packet).Reason.Contains("witness"));
                attempts.RemoveAt(round);
                Equal(true, Choose(Machine(), packet).Reason.Contains("round"));
            }
        });
        // S1, S4 and S5. A capability is not a timing or a production approval.
        Check("SolverTime_CpuOnly_UsesExplicitSnapshot", () =>
        {
            foreach (string arch in new[] { "x64", "arm64" })
            {
                var machine = Machine();
                machine["arch"] = arch;
                var result = Choose(machine);
                Equal("uncalibrated", result.Status);
                Equal("foam-cpu", result.Recommended);
                Equal(null, result.Fastest);
                Equal(0, result.Timings.Count);
                Equal(4, result.Exclusions.Count);
                Equal(true, result.Exclusions.ContainsKey("foam-gpu"));
                Equal(true, result.Exclusions.ContainsKey("su2-cpu"));
                machine["builds"] = new JsonObject();
                Equal("unavailable", Choose(machine).Status);
                Install(machine, "su2-cpu");
                Equal("su2-cpu", Choose(machine).Recommended);
                Install(machine, "foam-cpu");
                Equal("foam-cpu", Choose(machine).Recommended);
            }
        });
        Check("SolverTime_ResourceFloor_EnforcedWithoutMeasurements", () =>
        {
            var machine = Machine();
            foreach (int cells in new[] { 2048, 8192, 32768 })
            {
                var work = Cylinder with { Cells = cells };
                machine["freeRamMiB"] = 2047;
                Equal("unavailable", Choose(machine, request: work).Status);
                machine["freeRamMiB"] = 2048;
                Equal("foam-cpu", Choose(machine, request: work).Recommended);
            }
            foreach (var work in new[] { Cylinder with { Recipe = "re10-v2" }, Cylinder with { Cells = 2049 },
                Cylinder with { Threads = 2 }, Cylinder with { Threads = 9 } })
                Equal("unavailable", Choose(machine, request: work).Status);
        });
        Check("SolverTime_StudyStages_RequireCaseEvidenceAndExplainGaps", () =>
        {
            var machine = Machine();
            foreach (var (task, explanation) in new[] { ("wing", "CAD"), ("assembly", "assembly"),
                ("section", "section"), ("wing-adjoint", "gradient"), ("wing-transition-adjoint", "LM"),
                ("fsi", "static"), ("free-surface", "interIsoFoam") })
            {
                var result = Choose(machine, request: Cylinder with { Task = task });
                Equal("unavailable", result.Status, task);
                Equal(null, result.Recommended);
                Equal(true, (result.Reason + result.Scope).Contains(explanation, StringComparison.OrdinalIgnoreCase), task);
            }
        });
        Check("SolverTime_Request_RejectsUnknownOrInvalidFacts", () =>
        {
            var machine = Machine();
            foreach (var bad in new[] { Cylinder with { Task = "invented" }, Cylinder with { Cells = 0 },
                Cylinder with { Threads = -1 }, Cylinder with { Recipe = "CAPS" }, Cylinder with { Recipe = "" },
                Cylinder with { Recipe = new string('x', 65) }, Cylinder with { Recipe = "x/path" } })
                Refuses("SOLVER-TIME-REQUEST", () => Choose(machine, request: bad));
        });
        Check("SolverTime_Snapshot_RejectsMalformedOrUnsafeInput", () =>
        {
            string good = Machine().ToJsonString();
            foreach (string bad in new[] { "null", "{}", good.Insert(1, "\"cpu\":\"other\","),
                good.Replace("\"foam-cpu\":", "\"foam-cpu\":\"bad\",\"foam-cpu\":"),
                good.Replace("machine/1", "machine/2"), good.Replace("x64", "x86"),
                good.Replace("\"fixture\"", "null"), good.Replace("fixture", "cmd;run"),
                good.Replace("fixture", "../file"), good.Replace("fixture", "a\\u001bb"),
                good.Replace("6000", "8193"), good.Replace("6000", "-1"), good.Replace("6000", "1e900"),
                good.Replace("foam-cpu", "run"), good.Replace(new string('a', 64), new string('B', 64)),
                good.Insert(1, "\"path\":\"private\",") })
                Refuses("SOLVER-TIME-MACHINE", () => SolverSelector.Select(Cylinder, Encoding.UTF8.GetBytes(bad)));
        });
    }

    // A synthetic arm set shares the frozen envelope. Timings below are whole-wall milliseconds.
    private static JsonNode Campaign(params (string Route, int Ms)[] routes)
    {
        var packet = Example(2);
        var host = packet["machine"]!;
        host["gpu"] = JsonNode.Parse("""{"name":"Fixture CUDA","driver":"591.91","compute":"12.0","vramMiB":4096,"freeVramMiB":2048}""");
        var arms = packet["series"]!.AsArray();
        var template = arms.Single()!;
        arms.Clear();
        foreach (var (route, ms) in routes)
        {
            Install(host, route);
            var series = template.DeepClone();
            series["route"] = route;
            series["vramMiB"] = route.EndsWith("-gpu", StringComparison.Ordinal) ? 2048 : 0;
            foreach (var attempt in series["attempts"]!.AsArray())
            {
                attempt!["wallMs"] = ms;
                attempt["witness"] = route switch
                {
                    "foam-cpu" => "native",
                    "foam-petsc-cpu" => "petsc-cpu",
                    "foam-gpu" => "petsc-cuda",
                    "su2-cpu" => "su2-cpu",
                    "su2-gpu" => "su2-cuda",
                    _ => throw new InvalidOperationException()
                };
            }
            arms.Add(series);
        }
        return packet;
    }

    private static Selection Replay(JsonNode packet, string solver = "any") => Choose(packet["machine"]!, packet, solver: solver);

    private static JsonNode Machine() => Example(1);

    private static JsonNode Example(int index) => JsonNode.Parse(
        File.ReadAllText("docs/design/solver-time.md").Split("```json")[index].Split("```")[0])!;

    private static void Install(JsonNode machine, string route) => machine["builds"]![route] = new string('a', 64);

    private static Selection Choose(JsonNode machine, JsonNode? profile = null, Workload? request = null, string solver = "any") =>
        SolverSelector.Select(request ?? Cylinder, Encoding.UTF8.GetBytes(machine.ToJsonString()),
            profile is null ? null : Encoding.UTF8.GetBytes(profile.ToJsonString()), solver);
}
