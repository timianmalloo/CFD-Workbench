namespace CfdWorkbench.Core.SolverTime;

public sealed record Workload(string Task, string Recipe, int Cells, int Threads);

public sealed record RouteTiming(string Route, int Samples, decimal MedianSeconds, decimal MinSeconds,
    decimal MaxSeconds, decimal Spread);

public sealed record Selection(string Status, string? Recommended, string? Fastest, string Reason,
    string Recovery, string Scope, Workload Workload, string Arch, IReadOnlyList<RouteTiming> Timings,
    IReadOnlyDictionary<string, string> Exclusions, string RequiredSolver = "any")
{
    public IEnumerable<string> ComparedRoutes => Timings.Select(t => t.Route);
    public string? NativeControl => RequiredSolver == "su2" ? "foam-cpu serves only as an agreement control." : null;
}

public static class SolverSelector
{
    internal const int CylinderFloor = 2048;

    public static bool ValidSolver(string solver) => solver is "any" or "su2" or "openfoam";

    public static Selection Select(Workload request, byte[] machine, byte[]? profile = null, string requiredSolver = "any")
    {
        Guard.Require(TimingEvidence.Valid(request) && ValidSolver(requiredSolver), "SOLVER-TIME-REQUEST");
        var current = TimingEvidence.Current(machine);
        var campaign = profile is null ? null : TimingEvidence.Profile(profile);
        var exclusions = new Dictionary<string, string>();
        var timings = new List<RouteTiming>();
        string? fallback = null;
        string? unsupported = request.Task == "assembly" && requiredSolver == "su2"
            ? "Submerged assembly requires an OpenFOAM route." : Unsupported(request);
        foreach (var route in Route.All)
        {
            var series = campaign?.Series.SingleOrDefault(s => s.Route == route.Id && s.Workload == request);
            string? reason = unsupported is null ? Capability(request, route, current) : "Unsupported task or workload.";
            // Foreign evidence can neither qualify a timing nor veto a local fallback.
            string? mismatch = reason is null && series is not null ? Mismatch(route, current, campaign!.Machine) : null;
            if (reason is null && series is not null && mismatch is null)
            {
                var failure = series.Attempts.FirstOrDefault(a => a.Status != "pass");
                if (failure is not null) reason = $"Round {failure.Round} {failure.Status}.";
                else if (series.Threads > campaign!.Machine.Threads) reason = "Insufficient recorded execution slots.";
                else if (series.RamMiB > current.FreeRamMiB || series.RamMiB > campaign.Machine.FreeRamMiB)
                    reason = "Insufficient free RAM at current or recorded snapshot.";
                else if (route.IsGpu && (series.VramMiB > current.Gpu!.FreeVramMiB ||
                    series.VramMiB > (campaign.Machine.Gpu?.FreeVramMiB ?? 0)))
                    reason = "Insufficient free VRAM at current or recorded snapshot.";
            }
            if (reason is null)
            {
                if (request.Task == "cylinder" && !route.IsGpu && route.Matches(requiredSolver)) fallback ??= route.Id;
                reason = series is null ? "No matching calibration for this case and resource budget." :
                    mismatch ?? Ineligible(route, current, series, timings);
            }
            if (reason is null) timings.Add(Measure(series!));
            else exclusions.Add(route.Id, reason);
        }
        // Admit against the full campaign first. Only the competition is solver-specific.
        foreach (var route in Route.All.Where(r => !r.Matches(requiredSolver)))
        {
            if (timings.RemoveAll(t => t.Route == route.Id) > 0 && route.Id != "foam-cpu")
                exclusions.Add(route.Id, "Outside the required solver family.");
        }
        if (timings.Count > 0) return Rank(request, current.Arch, timings, exclusions, requiredSolver);
        string? evidence = null;
        if (fallback is not null) exclusions.Remove(fallback, out evidence);
        return new(fallback is null ? "unavailable" : "uncalibrated", fallback, null,
            unsupported ?? (fallback is null ? "No eligible CPU with a known resource budget." :
                $"Supported CPU fallback. {evidence}"),
            unsupported is null ? "Check the route requirements and calibrate this exact case locally." :
                "Review the study requirements before planning a separate qualification.", Scope(request),
            request, current.Arch, [], exclusions, requiredSolver);
    }

    private static Selection Rank(Workload request, string arch, List<RouteTiming> timings,
        Dictionary<string, string> exclusions, string requiredSolver)
    {
        var ranked = timings.OrderBy(t => t.MedianSeconds).ThenBy(t => t.Route, StringComparer.Ordinal).ToArray();
        var fastest = ranked[0];
        bool su2 = requiredSolver == "su2";
        var baseline = timings.Single(t => t.Route == (su2 ? "su2-cpu" : "foam-cpu"));
        string baselineName = su2 ? "SU2 CPU" : "native CPU";
        const string calibrate = "Calibrate other eligible routes locally for a comparison.";
        const string repeat = "Repeat the full comparison under stable conditions.";
        const string next = "Check production eligibility separately before scheduling a run.";
        if (ranked.Length == 1)
            return Decision("measured", baseline, su2 ? "SU2 CPU only. No comparative speedup." :
                "Native reference only. No comparative speedup.", calibrate);
        if (ranked.Any(t => t.Spread > 0.10m))
            return Decision("inconclusive", baseline, $"A spread exceeds 10%. Retain {baselineName}.", repeat);
        if (Overlaps(ranked))
            return Decision("inconclusive", baseline, $"The fastest timing range overlaps another route. Retain {baselineName}.", repeat);

        var cpus = ranked.Where(t => Route.All.Any(r => !r.IsGpu && r.Id == t.Route)).ToArray();
        var cpu = cpus[0];
        if (fastest == cpu)
            return Decision("measured", cpu, "The fastest CPU has a separate timing range.", next);
        decimal threshold = 1.20m * fastest.MedianSeconds;
        if (baseline.MedianSeconds >= threshold && cpu.MedianSeconds >= threshold)
            return Decision("measured", fastest, su2 ? "SU2 GPU speedup meets 1.20x against SU2 CPU." :
                "GPU speedup meets 1.20x against native and the fastest CPU.", next);
        if (Overlaps(cpus))
            return Decision("inconclusive", baseline, "GPU speedup is below 1.20x and CPU ranges overlap.", repeat);
        return Decision("measured", cpu, "GPU speedup is below 1.20x. Keep the fastest CPU.", next);

        Selection Decision(string status, RouteTiming recommended, string reason, string recovery) =>
            new(status, recommended.Route, fastest.Route, reason, recovery, Scope(request), request, arch, ranked, exclusions, requiredSolver);

        static bool Overlaps(RouteTiming[] sorted) => sorted.Skip(1).Any(t => sorted[0].MaxSeconds >= t.MinSeconds);
    }

    private static string? Mismatch(Route route, Machine current, Machine recorded)
    {
        if (current.Arch != recorded.Arch) return "Architecture changed.";
        if (current.Cpu != recorded.Cpu) return "CPU model changed.";
        if (current.Threads != recorded.Threads) return "Available threads changed.";
        if (current.RamMiB != recorded.RamMiB) return "Total ramMiB changed.";
        if (current.Power != recorded.Power) return "Power profile changed.";
        if (current.Builds[route.Id] != recorded.Builds.GetValueOrDefault(route.Id)) return "Route build changed or missing.";
        if (route.IsGpu && (current.Gpu!.Name != recorded.Gpu?.Name || current.Gpu.Driver != recorded.Gpu.Driver ||
            current.Gpu.Compute != recorded.Gpu.Compute || current.Gpu.VramMiB != recorded.Gpu.VramMiB))
            return "GPU model, driver, compute capability or total VRAM changed.";
        return null;
    }

    private static string? Ineligible(Route route, Machine current, Series series, List<RouteTiming> timings)
    {
        if (current.Power.Contains("unknown", StringComparison.OrdinalIgnoreCase)) return "Power profile unknown.";
        if (series.Attempts.Count != 6) return "Missing warm-up or timed round.";
        if (series.Attempts.Any(a => a.Witness != route.Witness)) return "Execution witness absent or incorrect.";
        if (route.Id != "foam-cpu" && timings.Count == 0) return "Missing valid native reference.";
        if (route.PairedCpu is string cpu && !timings.Any(t => t.Route == cpu)) return $"Missing paired control {cpu}.";
        return null;
    }

    private static RouteTiming Measure(Series series)
    {
        var ms = series.Attempts.Where(a => a.Round > 0).Select(a => a.WallMs!.Value).Order().ToArray();
        decimal spread;
        try { spread = (ms[^1] - ms[0]) / ms[2]; }
        catch (OverflowException) { throw new ContractError("SOLVER-TIME-PROFILE"); }
        return new(series.Route, ms.Length, ms[2] / 1000, ms[0] / 1000, ms[^1] / 1000, spread);
    }

    private static string? Unsupported(Workload request) => request.Task switch
    {
        "cylinder" when request.Recipe != "re10-v1" || request.Cells is not (2048 or 8192 or 32768) ||
            request.Threads != 1 => "Cylinder requires re10-v1, 2048, 8192 or 32768 cells and one thread.",
        "wing-adjoint" => "SU2 CPU discrete adjoints require gradient qualification for every objective and constraint.",
        "wing-transition-adjoint" => "No qualified joint LM transition derivative. Retain transition in forward evaluations.",
        "fsi" => "Static coupled FSI requires independent structural and coupling validation.",
        "free-surface" => "Transient full-span interIsoFoam needs two-phase validation. A pressure screen cannot establish ventilation or cavitation.",
        _ => null
    };

    private static string? Capability(Workload request, Route route, Machine current)
    {
        if (request.Task == "assembly" && route.Solver == "su2")
            return "Submerged assembly requires an OpenFOAM route.";
        if (request.Threads > current.Threads) return "Insufficient execution slots.";
        if (route.IsGpu && current.Gpu is null) return "No usable CUDA device.";
        if (!current.Builds.ContainsKey(route.Id)) return "Route build unavailable.";
        if (request.Task == "cylinder" && current.FreeRamMiB < CylinderFloor) return "Insufficient free RAM.";
        if (request.Task == "cylinder" && route.IsGpu && current.Gpu!.FreeVramMiB < CylinderFloor)
            return "Insufficient free VRAM.";
        return null;
    }

    private static string Scope(Workload request) => (request.Task switch
    {
        "wing" => "Steady submerged wing. Multipoint search uses direct forward evaluations. Gradients require independent qualification. ",
        "section" => "Steady submerged section only. ",
        "assembly" => "Steady submerged assembly only. No single-wing timing transfer. ",
        _ => ""
    }) + (request.Task is "wing" or "assembly"
        ? "After CAD return, regenerate geometry and verify the coordinate frame, mount and constraints. " : "") +
        "Advisory only. Whole-case time includes generation, staging, mesh checks, startup, writes and acceptance. " +
        "Excludes probing, initial WSL startup, installation, warm-up and kernel tracing.";
}
