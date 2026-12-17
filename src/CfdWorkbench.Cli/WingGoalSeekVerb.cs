using System.Globalization;
using System.Text;
using System.Text.Json;
using CfdWorkbench.Analysis;
using CfdWorkbench.Core;
using CfdWorkbench.Core.WingDesign;
using CfdWorkbench.Persistence;

namespace CfdWorkbench.Cli;

/// <summary>
/// <c>cfd-workbench wing brief|strategize|goal-seek|explain</c> (<c>FR-148..151</c>, <c>B1</c>).
/// Phase 1 ships live <c>wing brief</c> plus reusable hardened bounded I/O helpers; Phase 2 (Track 2) wires
/// <c>strategize</c>, <c>goal-seek</c>, and <c>explain</c>.
/// </summary>
internal static class WingGoalSeekVerb
{
    internal const int MaxJsonBytes = 4_194_304;
    private static readonly JsonSerializerOptions PrettyJson = new(JsonSerializerDefaults.Web) { WriteIndented = true, NewLine = "\n" };
    private static readonly JsonDocumentOptions StrictJsonOptions = new()
    {
        MaxDepth = 16,
        CommentHandling = JsonCommentHandling.Disallow,
        AllowTrailingCommas = false
    };

    public static async Task<int> RunAsync(
        string[] args,
        TextWriter output,
        AnalysisHost? analysis = null,
        CancellationToken cancellation = default)
    {
        _ = analysis;
        if (args.Length < 2)
        {
            await WriteUsageAsync(output);
            return 2;
        }

        string sub = args[1];
        if (sub is "--help" or "-h")
        {
            await WriteUsageAsync(output);
            return 2;
        }

        try
        {
            cancellation.ThrowIfCancellationRequested();
            return sub switch
            {
                "brief" => await RunBriefAsync(args, output, cancellation),
                "strategize" or "goal-seek" or "explain" => await WriteStubRefusalAsync(sub, args, output),
                _ => await WriteUnknownSubcommandAsync(output)
            };
        }
        catch (OperationCanceledException)
        {
            await output.WriteLineAsync("{\"code\":\"DOC-CANCELLED\"}");
            return 130;
        }
        catch (ContractError error)
        {
            await Cli.WriteAsync(output, new { schemaVersion = 1, code = error.Code, reason = error.Reason });
            return Cli.ExitForCode(error.Code);
        }
        catch (IOException)
        {
            await output.WriteLineAsync("{\"code\":\"DOC-IO\",\"reason\":\"File I/O failed.\"}");
            return 5;
        }
        catch (UnauthorizedAccessException)
        {
            await output.WriteLineAsync("{\"code\":\"DOC-IO\",\"reason\":\"File access was refused.\"}");
            return 5;
        }
    }

    private static async Task<int> WriteUnknownSubcommandAsync(TextWriter output)
    {
        await WriteUsageAsync(output);
        return 2;
    }

    private static async Task<int> WriteStubRefusalAsync(string sub, string[] args, TextWriter output)
    {
        bool asJson = args.Contains("--json", StringComparer.Ordinal);
        string msg = $"Subcommand 'wing {sub}' is scheduled for Phase 2 analysis wiring.";
        if (asJson)
            await Cli.WriteAsync(output, new { schemaVersion = 1, code = "WING-PHASE2-NOT-WIRED", reason = msg });
        else
            await output.WriteLineAsync(msg);
        return 2;
    }

    private static async Task WriteUsageAsync(TextWriter output)
    {
        string[] lines =
        [
            "Usage: cfd-workbench wing <subcommand> [options]",
            "  brief      --discipline <id> (--load-n <N> | --mass-kg <kg> [--kit-kg <kg>])",
            "             --speeds-kn <v1,v2[,v3]> [--depth-m <h>] [--max-span-m <b>]",
            "             [--area-cm2 <s>] [--fuselage-mm <L>] [--te-floor-mm <t>]",
            "             [--allow-thin-te <reason>] [--taper <r>] [--out <brief.json>] [--json]",
            "  strategize (--brief <brief.json> | <brief flags>) [--candidates 2..4] [--stations 3|4]",
            "             [--byok --prompt <text> [--confirm-payload-sha256 <hex>]] [--out <strategy.json>] [--out-dir <dir>] [--json]",
            "  goal-seek  (--strategy <strategy.json> | --brief <brief.json> | <brief flags>) [--max-evals <n>]",
            "             [--wall-budget-s <sec>] [--seed <k>] [--unfreeze-thickness] [--out <report.json>] [--out-dir <dir>] [--json]",
            "  explain    <report-or-strategy.json> [--candidate <slug>] [--json]",
            "Exit codes: 0 success, 2 invalid input/refusal, 4 geometry/budget limit, 5 file I/O (DOC-IO), 130 cancelled."
        ];
        foreach (string line in lines)
            await output.WriteLineAsync(line);
    }

    private static async Task<int> RunBriefAsync(string[] args, TextWriter output, CancellationToken cancellation)
    {
        bool asJson = false;
        string? discipline = null;
        double? loadN = null;
        double? massKg = null;
        double? kitKg = null;
        double? depthM = null;
        double? maxSpanM = null;
        double? areaCm2 = null;
        double? fuselageMm = null;
        double teFloorMm = 0.50;
        bool allowThinTe = false;
        string? thinTeReason = null;
        double? taper = null;
        string? speedsRaw = null;
        string? outPath = null;

        for (int i = 2; i < args.Length; i++)
        {
            string flag = args[i];
            switch (flag)
            {
                case "--json":
                    asJson = true;
                    break;
                case "--discipline":
                    discipline = NextArg(args, ref i, flag);
                    break;
                case "--load-n":
                    loadN = ParseDoubleArg(NextArg(args, ref i, flag), flag);
                    break;
                case "--mass-kg":
                    massKg = ParseDoubleArg(NextArg(args, ref i, flag), flag);
                    break;
                case "--kit-kg":
                    kitKg = ParseDoubleArg(NextArg(args, ref i, flag), flag);
                    break;
                case "--speeds-kn":
                    speedsRaw = NextArg(args, ref i, flag);
                    break;
                case "--depth-m":
                    depthM = ParseDoubleArg(NextArg(args, ref i, flag), flag);
                    break;
                case "--max-span-m":
                    maxSpanM = ParseDoubleArg(NextArg(args, ref i, flag), flag);
                    break;
                case "--area-cm2":
                    areaCm2 = ParseDoubleArg(NextArg(args, ref i, flag), flag);
                    break;
                case "--fuselage-mm":
                    fuselageMm = ParseDoubleArg(NextArg(args, ref i, flag), flag);
                    break;
                case "--te-floor-mm":
                    teFloorMm = ParseDoubleArg(NextArg(args, ref i, flag), flag);
                    break;
                case "--allow-thin-te":
                    allowThinTe = true;
                    thinTeReason = NextArg(args, ref i, flag);
                    break;
                case "--taper":
                    taper = ParseDoubleArg(NextArg(args, ref i, flag), flag);
                    break;
                case "--out":
                    outPath = NextArg(args, ref i, flag);
                    break;
                default:
                    throw new ContractError("WING-BRIEF-INVALID", $"Unknown option '{flag}'.");
            }
        }

        if (string.IsNullOrWhiteSpace(discipline))
            throw new ContractError("WING-BRIEF-INVALID", "Option --discipline <id> is required.");
        if (string.IsNullOrWhiteSpace(speedsRaw))
            throw new ContractError("WING-BRIEF-INVALID", "Option --speeds-kn <v1,v2[,v3]> is required.");

        var speeds = ParseSpeedList(speedsRaw);
        double? targetAreaM2 = areaCm2.HasValue ? areaCm2.Value / 10_000.0 : null;

        var brief = WingBriefCompiler.Compile(new WingBriefRequest(
            Discipline: discipline,
            LoadN: loadN,
            MassKg: massKg,
            KitKg: kitKg,
            SpeedsKn: speeds,
            DepthM: depthM,
            MaxSpanM: maxSpanM,
            TargetAreaM2: targetAreaM2,
            FuselageMm: fuselageMm,
            TeFloorMm: teFloorMm,
            AllowThinTeOverride: allowThinTe,
            ThinTeOverrideReason: thinTeReason,
            Taper: taper));

        string serialized = JsonSerializer.Serialize(brief, PrettyJson);
        if (!string.IsNullOrWhiteSpace(outPath))
            await WriteAtomicUtf8Async(outPath, serialized, cancellation);

        if (asJson)
            await output.WriteLineAsync(serialized);
        else
            await WriteHumanBriefAsync(output, brief);

        return 0;
    }

    private static async Task WriteHumanBriefAsync(TextWriter output, WingDesignBrief brief)
    {
        await output.WriteLineAsync(string.Create(CultureInfo.InvariantCulture,
            $"WING BRIEF | {brief.Discipline} | ITTC 15 C Seawater | Load {brief.LoadN:0.0} N | Depth {brief.DepthM:0.00} m"));
        await output.WriteLineAsync(string.Create(CultureInfo.InvariantCulture,
            $"Planform: span {brief.MaxSpanM:0.00} m, area {brief.TargetAreaM2 * 1e4:0} cm2, AR {brief.AspectRatio:0.00}, c_root {brief.EstimatedRootChordM * 1e3:0.0} mm, c_tip {brief.EstimatedTipChordM * 1e3:0.0} mm"));
        await output.WriteLineAsync($"Fuselage trim: {brief.FuselageTrimProvenance} | TE floor: {brief.TeFloorMm:0.00} mm");
        await output.WriteLineAsync("  Speed (kn) |   q (Pa) |  sigma | CL_req | Re_root (1e5) | Re_tip (1e5) | Admitted Bounds");
        foreach (var t in brief.OperatingTargets)
        {
            string status = t.InsideAdmittedReBracket ? "inside admitted bounds" : string.Join(", ", t.Warnings);
            await output.WriteLineAsync(string.Create(CultureInfo.InvariantCulture,
                $"  {t.SpeedKn,10:0.0} | {t.DynamicPressurePa,8:0} | {t.CavitationNumberSigma,6:0.00} | {t.RequiredCl,6:0.000} | {t.EstimatedReRoot / 1e5,13:0.00} | {t.EstimatedReTip / 1e5,12:0.00} | {status}"));
        }
        foreach (var w in brief.Warnings)
            await output.WriteLineAsync($"Warning [{w.Code}]: {w.Message}");
    }

    private static string NextArg(string[] args, ref int index, string flag)
    {
        if (index + 1 >= args.Length)
            throw new ContractError("WING-BRIEF-INVALID", $"Option '{flag}' requires a value.");
        return args[++index];
    }

    private static double ParseDoubleArg(string raw, string flag)
    {
        if (!double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out double value) || !double.IsFinite(value))
            throw new ContractError("WING-BRIEF-INVALID", $"Option '{flag}' must be a finite number.");
        return value;
    }

    private static double[] ParseSpeedList(string raw)
    {
        string[] parts = raw.Split(',', StringSplitOptions.TrimEntries);
        if (parts.Length == 0 || parts.Any(p => p.Length == 0))
            throw new ContractError("WING-BRIEF-INVALID", "Option --speeds-kn must be a comma-separated list of speeds.");
        var result = new double[parts.Length];
        for (int i = 0; i < parts.Length; i++)
        {
            if (!double.TryParse(parts[i], NumberStyles.Float, CultureInfo.InvariantCulture, out double v) || !double.IsFinite(v))
                throw new ContractError("WING-BRIEF-INVALID", "Option --speeds-kn contains a non-numeric speed.");
            result[i] = v;
        }
        return result;
    }

    /// <summary>
    /// Reads a bounded (&lt;= 4 MiB) JSON file via <see cref="UserFile.OpenRead"/> with target and ancestor
    /// reparse-point refusal and strict <see cref="JsonDocument"/> validation (MaxDepth = 16, no comments/trailing commas/duplicate keys).
    /// </summary>
    internal static async Task<JsonDocument> ReadBoundedJsonAsync(string path, CancellationToken cancellation = default)
    {
        cancellation.ThrowIfCancellationRequested();
        if (string.IsNullOrWhiteSpace(path))
            throw new ContractError("DOC-IO", "Input file path cannot be empty.");

        string fullPath;
        try { fullPath = Path.GetFullPath(path); }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            throw new ContractError("DOC-IO", "Input file path is invalid.");
        }

        if (HasReparsePointInPath(fullPath))
            throw new ContractError("DOC-IO", "Symbolic links and reparse points are refused.");

        byte[] bytes;
        try
        {
            await using var stream = UserFile.OpenRead(fullPath, FileOptions.Asynchronous | FileOptions.SequentialScan, bufferSize: 8192);
            if (stream.CanSeek && stream.Length > MaxJsonBytes)
                throw new ContractError("DOC-IO", "Input JSON exceeds the 4 MiB limit.");

            var buffer = new byte[MaxJsonBytes + 1];
            int used = 0;
            while (used < buffer.Length)
            {
                int read = await stream.ReadAsync(buffer.AsMemory(used), cancellation);
                if (read == 0) break;
                used += read;
            }
            if (used > MaxJsonBytes)
                throw new ContractError("DOC-IO", "Input JSON exceeds the 4 MiB limit.");
            bytes = buffer.AsSpan(0, used).ToArray();
        }
        catch (ContractError)
        {
            throw;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            throw new ContractError("DOC-IO", "Failed to read JSON input file.");
        }

        return ParseStrictJsonDocument(bytes);
    }

    internal static JsonDocument ParseStrictJsonDocument(byte[] utf8)
    {
        var readerOptions = new JsonReaderOptions
        {
            MaxDepth = StrictJsonOptions.MaxDepth,
            CommentHandling = StrictJsonOptions.CommentHandling,
            AllowTrailingCommas = StrictJsonOptions.AllowTrailingCommas
        };

        var stack = new Stack<HashSet<string>>();
        try
        {
            var reader = new Utf8JsonReader(utf8, readerOptions);
            while (reader.Read())
            {
                switch (reader.TokenType)
                {
                    case JsonTokenType.StartObject:
                        stack.Push(new HashSet<string>(StringComparer.Ordinal));
                        break;
                    case JsonTokenType.EndObject:
                        if (stack.Count > 0) stack.Pop();
                        break;
                    case JsonTokenType.PropertyName:
                        string name = reader.GetString() ?? "";
                        if (stack.Count > 0 && !stack.Peek().Add(name))
                            throw new ContractError("WING-ARTIFACT-INVALID", "Duplicate JSON keys are refused.");
                        break;
                }
            }
            return JsonDocument.Parse(utf8, StrictJsonOptions);
        }
        catch (ContractError)
        {
            throw;
        }
        catch (JsonException)
        {
            throw new ContractError("WING-ARTIFACT-INVALID", "JSON input failed strict schema parsing.");
        }
    }

    /// <summary>
    /// Writes UTF-8 text atomically via exclusive temp-flush-rename with target/ancestor reparse-point checks and <c>IO-A</c> cleanup.
    /// </summary>
    internal static async Task WriteAtomicUtf8Async(string path, string utf8Text, CancellationToken cancellation = default)
    {
        cancellation.ThrowIfCancellationRequested();
        if (string.IsNullOrWhiteSpace(path))
            throw new ContractError("DOC-IO", "Output file path cannot be empty.");

        string fullPath;
        try { fullPath = Path.GetFullPath(path); }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            throw new ContractError("DOC-IO", "Output file path is invalid.");
        }

        if (HasReparsePointInPath(fullPath))
            throw new ContractError("DOC-IO", "Symbolic links and reparse points are refused.");

        string? folder = Path.GetDirectoryName(fullPath);
        if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder))
            throw new ContractError("DOC-IO", "Output directory does not exist.");

        byte[] bytes = Encoding.UTF8.GetBytes(utf8Text);
        string temp = Path.Combine(folder, ".cfdw-" + Guid.NewGuid().ToString("N") + ".tmp");
        bool tempCreated = false;
        try
        {
            await using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                tempCreated = true;
                await stream.WriteAsync(bytes, cancellation);
                stream.Flush(flushToDisk: true);
            }
            cancellation.ThrowIfCancellationRequested();
            File.Move(temp, fullPath, overwrite: true);
        }
        catch (OperationCanceledException)
        {
            CleanupTemp(temp, tempCreated);
            throw;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            CleanupTemp(temp, tempCreated);
            throw new ContractError("DOC-IO", "Atomic file write failed.");
        }
        catch
        {
            CleanupTemp(temp, tempCreated);
            throw;
        }
    }

    private static void CleanupTemp(string temp, bool tempCreated)
    {
        if (!tempCreated) return;
        try { File.Delete(temp); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    internal static bool HasReparsePointInPath(string fullPath)
    {
        string? root = Path.GetPathRoot(fullPath);
        string? cur = fullPath;
        while (!string.IsNullOrEmpty(cur) && !string.Equals(cur, root, StringComparison.OrdinalIgnoreCase))
        {
            try
            {
                if (new FileInfo(cur).LinkTarget is not null || new DirectoryInfo(cur).LinkTarget is not null)
                    return true;
                if ((File.Exists(cur) || Directory.Exists(cur)) &&
                    (File.GetAttributes(cur) & FileAttributes.ReparsePoint) != 0)
                    return true;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return true;
            }
            cur = Path.GetDirectoryName(cur);
        }
        return false;
    }
}
