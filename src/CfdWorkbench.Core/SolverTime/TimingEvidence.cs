using System.Text.Json;
using System.Text.Json.Serialization;

namespace CfdWorkbench.Core.SolverTime;

internal sealed record Accelerator(string Name, string Driver, string Compute, int VramMiB, int FreeVramMiB);
internal sealed record Machine(string Schema, string Arch, string Cpu, int Threads, int RamMiB, int FreeRamMiB,
    string Power, Accelerator? Gpu, IReadOnlyDictionary<string, string> Builds);
internal sealed record Attempt(int Round, decimal? WallMs, string Status, string Witness);
internal sealed record Series(string Task, string Recipe, int Cells, int Threads, string Route, int RamMiB,
    int VramMiB, IReadOnlyList<Attempt> Attempts)
{
    internal Workload Workload => new(Task, Recipe, Cells, Threads);
}
internal sealed record Campaign(string Schema, Machine Machine, IReadOnlyList<Series> Series);

internal sealed record Route(string Id, string Witness, string? PairedCpu = null)
{
    internal bool IsGpu => PairedCpu is not null;
    internal string Solver => Id.StartsWith("su2-", StringComparison.Ordinal) ? "su2" : "openfoam";
    internal bool Matches(string requiredSolver) => requiredSolver == "any" || Solver == requiredSolver;

    // Controls precede the GPU routes which depend on them. Native is the first fallback.
    internal static readonly Route[] All = [
        new("foam-cpu", "native"),
        new("foam-petsc-cpu", "petsc-cpu"),
        new("su2-cpu", "su2-cpu"),
        new("foam-gpu", "petsc-cuda", "foam-petsc-cpu"),
        new("su2-gpu", "su2-cuda", "su2-cpu")
    ];
}

internal static class TimingEvidence
{
    private static readonly JsonSerializerOptions Strict = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        AllowDuplicateProperties = false,
        MaxDepth = 12
    };

    internal static Machine Current(byte[] data)
    {
        const string code = "SOLVER-TIME-MACHINE";
        var machine = Read<Machine>(data, code);
        Guard.Require(Valid(machine), code);
        return machine;
    }

    internal static Campaign Profile(byte[] data)
    {
        const string code = "SOLVER-TIME-PROFILE";
        var campaign = Read<Campaign>(data, code);
        Guard.Require(campaign.Schema == "cfdw.solver-time/1" && Valid(campaign.Machine), code);
        var keys = new HashSet<(Workload, string)>();
        foreach (var series in campaign.Series)
        {
            if (series is null || !Valid(series.Workload) || !keys.Add((series.Workload, series.Route)))
                throw new ContractError(code);
            var route = Route.All.SingleOrDefault(r => r.Id == series.Route) ?? throw new ContractError(code);
            int floor = series.Task == "cylinder" ? SolverSelector.CylinderFloor : 1;
            Guard.Require(series.RamMiB >= floor && (route.IsGpu ? series.VramMiB >= floor : series.VramMiB == 0), code);
            var rounds = new HashSet<int>();
            foreach (var attempt in series.Attempts)
            {
                if (attempt is null || attempt.Round is < 0 or > 5 || !rounds.Add(attempt.Round) ||
                    attempt.Status is not ("pass" or "failed" or "diverged" or "timeout" or "unverified" or "disagreed" or "interrupted") ||
                    (attempt.Witness != "none" && !Route.All.Any(r => r.Witness == attempt.Witness)) ||
                    (attempt.WallMs is decimal ms ? ms / 1000 <= 0 : attempt.Status == "pass"))
                    throw new ContractError(code);
            }
        }
        return campaign;
    }

    private static T Read<T>(byte[] data, string code) where T : class
    {
        if (data.Length > 1_048_576) throw new ContractError("SOLVER-TIME-LIMIT");
        try { return JsonSerializer.Deserialize<T>(data, Strict) ?? throw new ContractError(code); }
        catch (JsonException) { throw new ContractError(code); }
    }

    internal static bool Valid(Workload work) =>
        work.Task is "cylinder" or "wing" or "assembly" or "section" or "wing-adjoint" or
            "wing-transition-adjoint" or "fsi" or "free-surface" &&
        work.Recipe is { Length: > 0 and <= 64 } &&
        work.Recipe.All(c => char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c is '-' or '_') &&
        work.Cells > 0 && work.Threads > 0;

    private static bool Valid(Machine m) =>
        m.Schema == "cfdw.machine/1" && m.Arch is "x64" or "arm64" && Label(m.Cpu) &&
        m.Threads > 0 && Capacity(m.RamMiB, m.FreeRamMiB) && Label(m.Power) &&
        (m.Gpu is not { } gpu || Label(gpu.Name) && Label(gpu.Driver) && Label(gpu.Compute) &&
            Capacity(gpu.VramMiB, gpu.FreeVramMiB)) &&
        m.Builds.All(pair => Route.All.Any(r => r.Id == pair.Key) &&
            pair.Value is { Length: 64 } && pair.Value.All(char.IsAsciiHexDigitLower));

    private static bool Capacity(int total, int free) => total > 0 && free >= 0 && free <= total;

    private static bool Label(string value) => value.Length <= 256 && !string.IsNullOrWhiteSpace(value) &&
        value.All(c => char.IsLetterOrDigit(c) || " ()@+.,-_®™".Contains(c));
}
