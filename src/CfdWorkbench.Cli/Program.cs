using CfdWorkbench.Analysis;
using CfdWorkbench.Core;
using CfdWorkbench.Persistence;
using System.Reflection;
using System.Text.Json;

namespace CfdWorkbench.Cli;

public static class Cli
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true, NewLine = "\n" };

    public static byte[] ExampleBytes()
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("CfdWorkbench.Example.foil")
            ?? throw new ContractError("DOC-EXAMPLE-MISSING");
        using var memory = new MemoryStream();
        stream.CopyTo(memory);
        return memory.ToArray();
    }

    public static async Task<byte[]> ReadFoilBoundedAsync(string path, CancellationToken cancellation = default)
    {
        // The core's 1 MiB source ceiling is checked before allocating beyond one sentinel byte.
        const int maxBytes = 1_048_576;
        await using var stream = UserFile.OpenRead(path, FileOptions.Asynchronous | FileOptions.SequentialScan, bufferSize: 8192);
        if (stream.Length > maxBytes) throw new ContractError("DSL-LIMIT");
        var buffer = new byte[maxBytes + 1];
        int used = 0;
        while (used < buffer.Length)
        {
            int count = await stream.ReadAsync(buffer.AsMemory(used), cancellation);
            if (count == 0) return buffer.AsSpan(0, used).ToArray();
            used += count;
        }
        throw new ContractError("DSL-LIMIT");
    }

    public static int ExitForCode(string code) => code switch
    {
        "DOC-CANCELLED" or "GEOMETRY-CANCELLED" => 130,
        "DOC-VERSION" or "DOC-UNSUPPORTED-FIELD" or "DOC-UNSUPPORTED-PERSISTENCE" or "DOC-UNSUPPORTED-PLATFORM" or "DOC-NOT-A-FILE" or "DOC-CLOUD-ONLY" or
            "DSL-VERSION" or "DSL-UNSUPPORTED" => 3,
        "GEOMETRY-BUDGET" or "DSL-NOT-ASSESSED" or "DSL-LIMIT" => 4,
        "DOC-IO" or "DOC-CONFLICT" or "DOC-SAVE-UNCERTAIN" => 5,
        _ => 2
    };

    public static async Task<int> RunAsync(string[] args, TextWriter output, CancellationToken cancellation = default,
        AnalysisHost? analysis = null)
    {
        if (args.Length >= 1 && args[0] == "export") return await ExportVerb.RunAsync(args, output, cancellation);
        if (args.Length >= 1 && args[0] == "solver-setup") return await SolverSetupVerb.RunAsync(args, output, cancellation);
        if (args.Length >= 1 && args[0] == "solver-time") return await SolverTimeVerb.RunAsync(args, output, cancellation);
        if (args.Length >= 1 && args[0] == "cfd-run") return await CfdRunVerb.RunAsync(args, output, cancellation);
        if (args.Length >= 1 && args[0] == "results") return await ResultsVerb.RunAsync(args, output, cancellation);
        if (args.Length >= 1 && args[0] == "assistant") return await AssistantVerb.RunAsync(args, output, cancellation);
        if (args.Length >= 1 && args[0] == "notebook") return await NotebookVerb.RunAsync(args, output, cancellation);
        if (args.Length >= 1 && args[0] == "studio") return await StudioVerb.RunAsync(args, output, cancellation);
        if (args.Length >= 1 && args[0] == "wing") return await WingGoalSeekVerb.RunAsync(args, output, analysis, cancellation);
        if (args.Length >= 1 && args[0] == "seed") return await SeedVerb.RunAsync(args, output, cancellation);
        if (args.Length >= 1 && args[0] == "sweep") return await SweepVerb.RunSweepAsync(args, output, analysis, cancellation);
        if (args.Length >= 1 && args[0] == "optimize") return await OptimizeVerb.RunOptimizeAsync(args, output, analysis, cancellation);
        if (args.Length == 4 && args[0] == "analyse" && args[2] == "--op") return await AnalyseAsync(args[1], args[3], output, analysis, cancellation);
        if (args.Length == 3 && args[0] == "inspect" && args[2] == "--runs") return await InspectRunsAsync(args[1], output, cancellation);
        if (args.Length == 3 && args[0] == "inspect" && args[2] == "--sweeps") return await SweepVerb.InspectSweepsAsync(args[1], output, analysis, cancellation);
        if (args.Length == 3 && args[0] == "inspect" && args[2] == "--optimizations") return await OptimizeVerb.InspectOptimizationsAsync(args[1], output, cancellation);
        if (args.Length != 3 || args[0] != "inspect" || args[2] != "--json")
        {
            await output.WriteLineAsync("Usage: cfd-workbench inspect <example|path.foil|path.cfdw> --json");
            await output.WriteLineAsync("       cfd-workbench inspect <path.cfdw> --runs");
            await output.WriteLineAsync("       cfd-workbench inspect <path.cfdw> --sweeps");
            await output.WriteLineAsync("       cfd-workbench inspect <path.cfdw> --optimizations");
            await output.WriteLineAsync("       cfd-workbench seed --preset <id|purpose> [options] [--acknowledge-flagged] [--out <path.cfdw>]");
            await output.WriteLineAsync("       cfd-workbench analyse <example|path.foil|path.cfdw> --op <json>");
            await output.WriteLineAsync("       cfd-workbench sweep preview|run <example|path.foil|path.cfdw> --grid <json> [--out <path.cfdw>]");
            await output.WriteLineAsync("       cfd-workbench optimize preview|run <example|path.foil|path.cfdw> [--spec <json>] [--out <path.cfdw>]");
            await output.WriteLineAsync("       cfd-workbench export <example|path.foil|path.cfdw> --format dat|stl|3mf|step|3dm --out <path> [options]");
            await output.WriteLineAsync("         (a wrong export command prints every option and exit code)");
            await output.WriteLineAsync("       cfd-workbench solver-setup survey|status|report [--store <dir>] [--route <id>] [--json]; solver-setup run|remove [--root <dir>] [--distro <name>] [--accept-terms] [--json]");
            await output.WriteLineAsync("       cfd-workbench cfd-run emit|status|harvest <input> [options] [--json]");
            await output.WriteLineAsync("       " + SolverTimeVerb.Usage);
            await output.WriteLineAsync("       cfd-workbench results inspect|candidates|paraview <input> [options] [--json]");
            await output.WriteLineAsync("       cfd-workbench assistant status|eval|preview|audit|profile|council [options] [--store <dir>] [--json]");
            await output.WriteLineAsync("       cfd-workbench notebook inspect|validate <path.cfdw> [--json]");
            await output.WriteLineAsync("       cfd-workbench studio cmd|parse-foilreq|compile-simreq|inspect|audit [options] [--json]");
            await output.WriteLineAsync("       cfd-workbench wing brief|strategize|goal-seek|council|explain [options] [--json]");
            return 2;
        }
        string input = args[1];
        bool example = input == "example";
        bool native = NativeProject.IsProjectPath(input);
        if (!example && !native && !input.EndsWith(".foil", StringComparison.OrdinalIgnoreCase))
        {
            await output.WriteLineAsync("{\"code\":\"DOC-TYPE\"}");
            return 2;
        }
        try
        {
            cancellation.ThrowIfCancellationRequested();
            using var session = native ? await OpenAsync(input, cancellation) : new AuthoringSession();
            byte[] source;
            if (native)
            {
                source = session.Snapshot().Source;
            }
            else
            {
                source = example ? ExampleBytes() : await ReadFoilBoundedAsync(input, cancellation);
                var parsed = FoilSource.Parse(source);
                if (!parsed.IsParsed)
                {
                    string code = parsed.Diagnostics.FirstOrDefault()?.Code ?? "DSL-INVALID";
                    await WriteAsync(output, new { schemaVersion = 1, code, diagnostics = parsed.Diagnostics });
                    return ExitForCode(code);
                }
                byte[] candidate = FoilSource.MaterializeIds(parsed);
                if (!candidate.AsSpan().SequenceEqual(source))
                {
                    await WriteAsync(output, new { schemaVersion = 1, code = "DSL-IDS-REQUIRED", candidateSource = System.Text.Encoding.UTF8.GetString(candidate), diagnostics = parsed.Diagnostics });
                    return 2;
                }
                var admission = Geometry.Assess(parsed);
                if (admission.Status != GeometryStatus.Certified)
                {
                    await WriteAsync(output, new { schemaVersion = 1, code = admission.Code, assessment = new { status = admission.Status.ToString(), admission.Reason }, diagnostics = parsed.Diagnostics });
                    return admission.Status == GeometryStatus.Unsupported ? 3 : admission.Status == GeometryStatus.NotAssessed ? 4 : 2;
                }
                session.Open(source, Guid.NewGuid().ToString("D"), false);
            }
            var inspection = session.InspectAccepted();
            var view = session.Snapshot();
            var certificate = inspection.Geometry.Certificate;
            var points = new List<object>();
            if (certificate is not null)
            {
                foreach (double eta in new[] { 0d, .5d, 1d })
                {
                    foreach (var sample in new (double X, bool Upper)[] { (0, true), (.5, true), (1, true), (.5, false), (1, false) })
                    {
                        var point = Geometry.PointAt(certificate, eta, sample.X, sample.Upper, cancellationToken: cancellation);
                        points.Add(new { eta, normalizedX = sample.X, side = sample.Upper ? "upper" : "lower", xMeters = point.X, yMeters = point.Y, zMeters = point.Z });
                    }
                }
            }
            var section = certificate is null ? null : Geometry.SectionAt(certificate, .5, .5, cancellationToken: cancellation);
            object? pointModel = null;
            {
                var plan = Planform.View(source, "accepted", 0);
                static object Rail(CurveView curve) => curve.Points.Select(point => new
                {
                    id = point.Id,
                    role = point.Role.ToString(),
                    kind = point.Kind?.ToString(),
                    locks = point.Locks,
                    freedom = point.Freedom.ToString(),
                    ordinate = point.Ordinate,
                    aftMeters = point.Ordinate
                }).ToArray();
                pointModel = new
                {
                    leading = Rail(plan.Leading),
                    trailing = Rail(plan.Trailing),
                    dihedral = Rail(Channels.View(source, "dihedral", "accepted", 0)),
                    twist = Rail(Channels.View(source, "twist", "accepted", 0)),
                    thickness = Rail(Channels.View(source, "thickness", "accepted", 0))
                };
            }
            var setupProjection = SeedVerb.SetupProjection(session);
            if (setupProjection is not null)
            {
                await WriteAsync(output, new
                {
                    schemaVersion = 1,
                    points = pointModel,
                    sectionPoints = Sections.Points(source),
                    acceptedSourceSha256 = view.SourceHash,
                    definitionHash = view.SurfaceHash,
                    evaluator = inspection.Authored.Binding.Evaluator,
                    projectId = session.Envelope().ProjectId,
                    designId = inspection.Authored.Binding.DesignId,
                    acceptedId = view.AcceptedId,
                    assessment = new { status = inspection.Geometry.Status.ToString(), code = inspection.Geometry.Code, reason = inspection.Geometry.Reason,
                        placementErrorMetersUpper = certificate?.PlacementWidthUpper, samplingError = "Not assessed" },
                    diagnostics = inspection.Authored.Diagnostics,
                    derived = new { points, pointUnit = "m", centerSection = section, centerSectionEta = .5,
                        centerSectionNormalizedX = .5, centerSectionUnit = "z/c", provenance = "accepted" },
                    setup = setupProjection,
                    localEvents = session.ReadLocalEvents().Select(e => new { e.Operation, e.Outcome, e.DurationMilliseconds, e.InputBytes, e.OutputBytes, e.Generation, e.PublicationKnown, e.DurabilityConfirmed })
                });
            }
            else
            {
                await WriteAsync(output, new
                {
                    schemaVersion = 1,
                    points = pointModel,
                    sectionPoints = Sections.Points(source),
                    acceptedSourceSha256 = view.SourceHash,
                    definitionHash = view.SurfaceHash,
                    evaluator = inspection.Authored.Binding.Evaluator,
                    projectId = session.Envelope().ProjectId,
                    designId = inspection.Authored.Binding.DesignId,
                    acceptedId = view.AcceptedId,
                    assessment = new { status = inspection.Geometry.Status.ToString(), code = inspection.Geometry.Code, reason = inspection.Geometry.Reason,
                        placementErrorMetersUpper = certificate?.PlacementWidthUpper, samplingError = "Not assessed" },
                    diagnostics = inspection.Authored.Diagnostics,
                    derived = new { points, pointUnit = "m", centerSection = section, centerSectionEta = .5,
                        centerSectionNormalizedX = .5, centerSectionUnit = "z/c", provenance = "accepted" },
                    localEvents = session.ReadLocalEvents().Select(e => new { e.Operation, e.Outcome, e.DurationMilliseconds, e.InputBytes, e.OutputBytes, e.Generation, e.PublicationKnown, e.DurabilityConfirmed })
                });
            }
            return inspection.Geometry.Status switch { GeometryStatus.Certified => 0, GeometryStatus.Unsupported => 3, _ => 4 };
        }
        catch (OperationCanceledException) { await output.WriteLineAsync("{\"code\":\"DOC-CANCELLED\"}"); return 130; }
        catch (ContractError error)
        {
            await WriteAsync(output, new { code = error.Code });
            return ExitForCode(error.Code);
        }
        catch (IOException) { await output.WriteLineAsync("{\"code\":\"DOC-IO\"}"); return 5; }
        catch (UnauthorizedAccessException) { await output.WriteLineAsync("{\"code\":\"DOC-IO\"}"); return 5; }
    }

    internal static Task WriteAsync(TextWriter output, object value) => output.WriteLineAsync(JsonSerializer.Serialize(value, Json));

    /// <summary>
    /// <c>analyse &lt;example|path.foil|path.cfdw&gt; --op &lt;json&gt;</c>: one evaluation of the accepted revision through
    /// the GUI's service and the GUI's operating-point builder, so the run key is the GUI's (CLI-01). Prints the run; the
    /// file is not written. <c>op</c> holds <c>speed</c> (m/s) and <c>alphaDeg</c>, optionally <c>hRef</c> (m) and
    /// <c>water</c> {<c>temperatureC</c>, <c>salinityGPerKg</c>}; any other member is refused (<c>ANA-INPUT-OP</c>).
    /// </summary>
    private static async Task<int> AnalyseAsync(string input, string op, TextWriter output, AnalysisHost? analysis,
        CancellationToken cancellation)
    {
        try
        {
            cancellation.ThrowIfCancellationRequested();
            var (point, temperatureC, salinity) = ParseOp(op);
            if (analysis is null) throw new ContractError("ANA-METHOD-UNAVAILABLE", "no wing method is installed in this build");
            using var session = await OpenAsync(input, cancellation);
            var service = new AnalysisService(session, analysis.Method);
            var run = await service.EvaluateAsync(point, analysis.ResolveWater(session, temperatureC, salinity), Tier.VlmStrip, new Scope.Wing(), cancellation);
            await WriteAsync(output, new { schemaVersion = 1, run });
            return run.Outcome is RunOutcome.Failed failed ? ExitForCode(failed.Code) : 0;
        }
        catch (OperationCanceledException) { await output.WriteLineAsync("{\"code\":\"DOC-CANCELLED\"}"); return 130; }
        catch (ContractError error) { await WriteAsync(output, new { code = error.Code, reason = error.Reason }); return ExitForCode(error.Code); }
        catch (IOException) { await output.WriteLineAsync("{\"code\":\"DOC-IO\"}"); return 5; }
        catch (UnauthorizedAccessException) { await output.WriteLineAsync("{\"code\":\"DOC-IO\"}"); return 5; }
    }

    /// <summary>
    /// <c>inspect &lt;path.cfdw&gt; --runs</c>: every stored run in document order with its key recomputed from the
    /// manifest (never the stored one), its integrity and its revision ordinal; and the tombstones retention left.
    /// </summary>
    private static async Task<int> InspectRunsAsync(string input, TextWriter output, CancellationToken cancellation)
    {
        if (!NativeProject.IsProjectPath(input))
        {
            await output.WriteLineAsync("{\"code\":\"DOC-TYPE\"}");
            return 2;
        }
        try
        {
            using var session = await OpenAsync(input, cancellation);
            var ledger = session.ReadRuns();
            var runs = ledger.Runs.Select(stored => new
            {
                stored.Run.RunId,
                runKey = RunRecord.RecomputedKey(stored.Run),
                integrity = stored.Integrity.ToString(),
                outcome = stored.Run.Outcome is RunOutcome.Failed failed ? failed.Code : "Completed",
                stored.Run.Tier,
                method = new { stored.Run.Method.Id, stored.Run.Method.Version },
                stored.Run.Inputs.AcceptedId,
                revision = Revision(session, stored.Run.Inputs.AcceptedId),
                stored.Run.Op,
                water = new { stored.Run.Water.TemperatureC, stored.Run.Water.SalinityGPerKg },
                strips = stored.Run.Strips.Count
            }).ToArray();
            var pruned = ledger.Pruned.Select(tombstone => new { tombstone.RunId, tombstone.RunKey });
            // The member is omitted when the document has no record, so the output for every existing document is byte-identical.
            if (DiscrepancyListing(session) is { } discrepancies)
                await WriteAsync(output, new { schemaVersion = 1, runs, pruned, discrepancies });
            else
                await WriteAsync(output, new { schemaVersion = 1, runs, pruned });
            return 0;
        }
        catch (OperationCanceledException) { await output.WriteLineAsync("{\"code\":\"DOC-CANCELLED\"}"); return 130; }
        catch (ContractError error) { await WriteAsync(output, new { code = error.Code }); return ExitForCode(error.Code); }
        catch (IOException) { await output.WriteLineAsync("{\"code\":\"DOC-IO\"}"); return 5; }
        catch (UnauthorizedAccessException) { await output.WriteLineAsync("{\"code\":\"DOC-IO\"}"); return 5; }
    }

    /// <summary>
    /// The Discrepancy records in canonical orientation, each with its integrity and its lines as stored; null when the document
    /// holds none (design a3d-compare.md 3). The integrity is recomputed from the two runs with the rule the record names
    /// (<see cref="Compare.Verify"/>), never read from the file.
    /// </summary>
    internal static IReadOnlyList<object>? DiscrepancyListing(AuthoringSession session)
    {
        var records = session.ReadDiscrepancies();
        if (records.Count == 0) return null;
        var runs = session.ReadRuns().Runs;
        var values = Compare.Derivation(session.AcceptedSourceOf);
        return records.Select(record =>
        {
            var first = runs.FirstOrDefault(stored => stored.Run.RunId == record.BaseRunId);
            var second = runs.FirstOrDefault(stored => stored.Run.RunId == record.ComparedRunId);
            var integrity = first?.Integrity == RunIntegrity.Intact && second?.Integrity == RunIntegrity.Intact
                ? Compare.Verify(record, first.Run, second.Run, values) : DiscrepancyIntegrity.RunFailedCheck;
            return (object)new
            {
                record.Id, record.BaseRunId, record.ComparedRunId, rule = new { id = record.Rule.Id, version = record.Rule.Version },
                integrity = integrity.ToString(),
                lines = record.Lines.Select(line =>
                {
                    var member = new Dictionary<string, object?> { ["quantity"] = line.Quantity, ["base"] = line.Base, ["compared"] = line.Compared };
                    if (line.Delta is not null) member["delta"] = line.Delta;
                    if (line.Undefined is not null) member["undefined"] = line.Undefined;
                    if (line.NotCompared is not null) member["notCompared"] = line.NotCompared;
                    return member;
                }).ToArray()
            };
        }).ToArray();
    }

    // The session's own label for the revision a run was made on: the ordinal and the rail of the edit that made it.
    private static object Revision(AuthoringSession session, string acceptedId)
    {
        var label = session.RevisionOf(acceptedId);
        return new { ordinal = label.Ordinal, rail = label.Rail };
    }

    // Validates typed path parts with the store's own component rule before Path.GetFullPath can strip trailing
    // dots/spaces or collapse traversal segments, then normalises to the drive-letter backslash form ProjectStore expects (FR-371).
    private static string ResolveProjectPath(string path)
    {
        if (string.IsNullOrEmpty(path) || path.Length > 32767)
            throw new ContractError("DOC-UNSUPPORTED-PERSISTENCE");
        try { _ = new System.Text.UTF8Encoding(false, true).GetBytes(path); }
        catch (System.Text.EncoderFallbackException) { throw new ContractError("DOC-UNSUPPORTED-PERSISTENCE"); }

        // Only drive-letter absolute (X:\... or X:/...) or relative paths; any leading separator (UNC, device, rooted) is refused.
        string rest;
        if (path.Length >= 4 && char.IsAsciiLetter(path[0]) && path[1] == ':' && path[2] is '\\' or '/')
            rest = path[3..];
        else if (path[0] is '\\' or '/')
            throw new ContractError("DOC-UNSUPPORTED-PERSISTENCE");
        else
            rest = path;

        string[] parts = rest.Split('\\', '/');
        if (parts.Length is < 1 or > 256)
            throw new ContractError("DOC-UNSUPPORTED-PERSISTENCE");
        for (int i = 0; i < parts.Length; i++)
        {
            string part = parts[i];
            if (i < parts.Length - 1 && part is "." or "..") continue;
            if (!ProjectStore.IsValidPathComponent(part))
                throw new ContractError("DOC-UNSUPPORTED-PERSISTENCE");
        }
        if (parts[^1].StartsWith(".cfd-", StringComparison.OrdinalIgnoreCase))
            throw new ContractError("DOC-UNSUPPORTED-PERSISTENCE");

        try { return Path.GetFullPath(path); }
        catch (Exception error) when (error is ArgumentException or NotSupportedException or PathTooLongException)
        {
            throw new ContractError("DOC-UNSUPPORTED-PERSISTENCE");
        }
    }

    // The accepted revision of a native document, the Example or a .foil (the inspect path's three inputs).
    internal static async Task<AuthoringSession> OpenAsync(string input, CancellationToken cancellation)
    {
        cancellation.ThrowIfCancellationRequested();
        var session = new AuthoringSession();
        try
        {
            if (NativeProject.IsProjectPath(input))
            {
                using var store = new ProjectStore(session);
                session.Reopen((await store.ReadAsync(ResolveProjectPath(input), cancellation)).Image);
            }
            else if (input == "example" || input.EndsWith(".foil", StringComparison.OrdinalIgnoreCase))
            {
                byte[] source = input == "example" ? ExampleBytes() : await ReadFoilBoundedAsync(input, cancellation);
                session.Open(source, Guid.NewGuid().ToString("D"), true);
            }
            else throw new ContractError("DOC-TYPE");
            return session;
        }
        catch
        {
            session.Dispose();
            throw;
        }
    }

    private static (OperatingPoint Op, double? TemperatureC, double? Salinity) ParseOp(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object) throw Malformed("the operating point is not an object");
            string[] allowed = ["speed", "alphaDeg", "hRef", "water"];
            if (root.EnumerateObject().Any(member => !allowed.Contains(member.Name, StringComparer.Ordinal)))
                throw Malformed("the operating point has an unknown member");
            double? hRef = root.TryGetProperty("hRef", out var depth) && depth.ValueKind != JsonValueKind.Null ? Number(depth) : null;
            double? temperatureC = null, salinity = null;
            if (root.TryGetProperty("water", out var water))
            {
                if (water.ValueKind != JsonValueKind.Object ||
                    water.EnumerateObject().Any(member => member.Name is not ("temperatureC" or "salinityGPerKg")))
                    throw Malformed("the water member has an unknown shape");
                if (water.TryGetProperty("temperatureC", out var t)) temperatureC = Number(t);
                if (water.TryGetProperty("salinityGPerKg", out var s)) salinity = Number(s);
            }
            if (!root.TryGetProperty("speed", out var speed) || !root.TryGetProperty("alphaDeg", out var alpha))
                throw Malformed("speed and alphaDeg are required");
            var point = OperatingPoints.Custom(Number(speed), Number(alpha), hRef);
            OperatingPoints.Validate(point);
            return (point, temperatureC, salinity);
        }
        catch (JsonException) { throw Malformed("the operating point is not JSON"); }

        static double Number(JsonElement element) =>
            element.ValueKind == JsonValueKind.Number && element.TryGetDouble(out double value) ? value : throw Malformed("a member is not a number");
        static ContractError Malformed(string reason) => new("ANA-INPUT-OP", reason);
    }
}

/// <summary>
/// What <c>analyse</c> runs: the wing method and the water-table lookup (temperature °C, salinity g/kg). The composition
/// root passes it; a check passes its own method (design §18.2: in process via <see cref="Cli.RunAsync"/>).
/// </summary>
public sealed record AnalysisHost(IWingMethod Method, Func<double, double, WaterRecord> Water)
{
    internal WaterRecord ResolveWater(AuthoringSession session, double? temperatureC, double? salinity)
    {
        var project = OperatingPoints.ProjectWater(session);
        return Water(temperatureC ?? project.TemperatureC ?? OperatingPoints.DefaultTemperatureC,
            salinity ?? project.SalinityGPerKg ?? OperatingPoints.SaltSalinityGPerKg);
    }
}

internal static class Program
{
    private static async Task<int> Main(string[] args)
    {
        using var cancellation = new CancellationTokenSource();
        ConsoleCancelEventHandler handler = (_, eventArgs) => { eventArgs.Cancel = true; cancellation.Cancel(); };
        Console.CancelKeyPress += handler;
        try { return await Cli.RunAsync(args, Console.Out, cancellation.Token, new AnalysisHost(new ProductWingMethod(), WaterTable.At)); }
        finally { Console.CancelKeyPress -= handler; }
    }
}
