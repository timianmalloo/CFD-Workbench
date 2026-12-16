using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using CfdWorkbench.Core;
using CfdWorkbench.Core.SolverTime;

namespace CfdWorkbench.Cli;

internal static class SolverTimeVerb
{
    internal const string Usage = "cfd-workbench solver-time select --machine <file> [--profile <file>] " +
        "--task <stage> --recipe <id> --cells <count> --threads <count> [--solver any|su2|openfoam] [--json]";
    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    internal static async Task<int> RunAsync(string[] args, TextWriter output, CancellationToken cancellation)
    {
        bool json = args.Contains("--json");
        using var operation = new Activity("solver-time.select").Start();
        long start = Stopwatch.GetTimestamp();
        Selection decision;
        try
        {
            cancellation.ThrowIfCancellationRequested();
            var (work, current, profile, solver) = Parse(args);
            // Share the CLI's user-file opener, 1 MiB ceiling and growth sentinel.
            byte[] machineBytes = await Cli.ReadFoilBoundedAsync(current, cancellation);
            byte[]? profileBytes = profile is null ? null : await Cli.ReadFoilBoundedAsync(profile, cancellation);
            decision = SolverSelector.Select(work, machineBytes, profileBytes, solver);
        }
        catch (ContractError error)
        {
            return error.Code switch
            {
                "DSL-LIMIT" or "SOLVER-TIME-LIMIT" => await Refuse("SOLVER-TIME-LIMIT", "Use files no larger than 1 MiB.", 4),
                "SOLVER-TIME-MACHINE" => await Refuse(error.Code, "Supply a valid cfdw.machine/1 snapshot.", 2),
                "SOLVER-TIME-PROFILE" => await Refuse(error.Code, "Supply a valid cfdw.solver-time/1 campaign.", 2),
                _ => await Refuse("SOLVER-TIME-REQUEST", Usage, 2)
            };
        }
        catch (OperationCanceledException) { return await Refuse("SOLVER-TIME-CANCELLED", "Selection cancelled.", 130); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return await Refuse("SOLVER-TIME-IO", "Check the input files and read permissions.", 5);
        }

        operation.SetTag("status", decision.Status);
        operation.SetTag("recommended", decision.Recommended);
        var elapsed = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        if (json)
        {
            var result = JsonSerializer.SerializeToNode(decision, Json)!;
            result["selectionMs"] = elapsed;
            await output.WriteLineAsync(result.ToJsonString());
        }
        else
        {
            var w = decision.Workload;
            await output.WriteLineAsync($"Recommended {decision.Recommended ?? "none"} ({decision.Status}). Fastest measured {decision.Fastest ?? "none"}.");
            string compared = decision.Timings.Count == 0 ? "none" : string.Join(", ", decision.ComparedRoutes);
            await output.WriteLineAsync($"Required solver {decision.RequiredSolver}. Compared routes {compared}.");
            if (decision.NativeControl is { } control) await output.WriteLineAsync(control);
            await output.WriteLineAsync(FormattableString.Invariant($"{w.Task} / {w.Recipe}, {w.Cells} cells, {w.Threads} thread(s), {decision.Arch}. {decision.Scope}"));
            await output.WriteLineAsync(decision.Reason);
            foreach (var t in decision.Timings)
                await output.WriteLineAsync(FormattableString.Invariant(
                    $"{t.Route} median {Seconds(t.MedianSeconds)}, range {Seconds(t.MinSeconds)} to {Seconds(t.MaxSeconds)}, {t.Samples} samples, spread {t.Spread:P2}."));
            foreach (var (route, exclusion) in decision.Exclusions)
                await output.WriteLineAsync($"{route} excluded. {exclusion}");
            await output.WriteLineAsync(FormattableString.Invariant($"Selection took {elapsed:F2} ms."));
            await output.WriteLineAsync(decision.Recovery);
        }
        return 0;

        static string Seconds(decimal value) => value.ToString("0.000######################### 's'", CultureInfo.InvariantCulture);

        async Task<int> Refuse(string code, string recovery, int exit)
        {
            operation.SetStatus(ActivityStatusCode.Error, code);
            await output.WriteLineAsync(json ? JsonSerializer.Serialize(new { status = "invalid", code, recovery }) : $"{code}. {recovery}");
            return exit;
        }
    }

    private static (Workload Work, string Machine, string? Profile, string Solver) Parse(string[] args)
    {
        var options = new Dictionary<string, string>();
        if (args is not [_, "select", ..]) throw Invalid();
        for (int i = 2; i < args.Length; i++)
        {
            string key = args[i];
            if (key is not ("--machine" or "--profile" or "--task" or "--recipe" or "--cells" or "--threads" or "--solver" or "--json"))
                throw Invalid();
            if (key != "--json" && (++i >= args.Length || args[i].StartsWith("--", StringComparison.Ordinal) ||
                string.IsNullOrWhiteSpace(args[i]))) throw Invalid();
            if (!options.TryAdd(key, args[i])) throw Invalid();
        }
        string solver = options.GetValueOrDefault("--solver", "any");
        if (!SolverSelector.ValidSolver(solver)) throw Invalid();
        return (new(Required("--task"), Required("--recipe"), Number("--cells"), Number("--threads")),
            Required("--machine"), options.GetValueOrDefault("--profile"), solver);

        string Required(string key) => options.GetValueOrDefault(key) ?? throw Invalid();
        int Number(string key) => int.TryParse(Required(key), NumberStyles.None, CultureInfo.InvariantCulture, out int value)
            ? value : throw Invalid();
        static ContractError Invalid() => new("SOLVER-TIME-REQUEST");
    }
}
