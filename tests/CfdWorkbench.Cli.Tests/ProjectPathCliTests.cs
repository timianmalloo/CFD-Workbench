using System.Text.Json;
using CfdWorkbench.Cli;

/// <summary>
/// FR-371: every CLI verb that reads a project must open the same path forms that <c>seed --out</c> writes
/// (relative paths, forward slashes, backslashes, and spaces), keep today's behaviour for a nonexistent folder
/// (<c>DOC-CONFLICT</c>, exit 5) and an existing file (overwrite on <c>seed --out</c>, open on <c>inspect</c>),
/// and preserve <c>ProjectStore</c>'s safety refusals (<c>DOC-UNSUPPORTED-PERSISTENCE</c>, exit 3).
/// </summary>
internal static class ProjectPathCliTests
{
    public static async Task<int> RunAsync(string[]? only = null)
    {
        int failures = 0;
        failures += await RunOne("ProjectPathCli_SeedAndInspect_PathFormsMissingFolderExistingAndSafety", CheckSeedAndInspectPathsAsync, only);
        failures += await RunOne("ProjectPathCli_TypedPathTable_OpenAndRefuse", CheckTypedPathTableAsync, only);
        failures += await RunOne("ProjectPathCli_InspectOptimizations_CancelledBeforeResolve", CheckInspectOptimizationsCancelledAsync, only);
        failures += await RunOne("ProjectPathCli_OtherVerbs_RelativeAndForwardSlashPaths", CheckOtherVerbsPathsAsync, only);
        return failures;
    }

    private static async Task<int> RunOne(string name, Func<Task> check, string[]? only)
    {
        if (only is { Length: > 0 } && !only.Any(p => name.StartsWith(p, StringComparison.Ordinal))) return 0;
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

    private static async Task CheckSeedAndInspectPathsAsync()
    {
        string originalCwd = Environment.CurrentDirectory;
        string? work = null;
        try
        {
            work = TestTemp.NewDirectory("cli-project-path-");
            string sub = Path.Combine(work, "sub");
            string spaceDir = Path.Combine(work, "dir with space");
            Directory.CreateDirectory(sub);
            Directory.CreateDirectory(spaceDir);
            Environment.CurrentDirectory = work;

            // 1. Relative, forward slashes, backslashes, and paths with spaces: what seed writes, inspect opens.
            string[] validPaths =
            [
                "relative.cfdw",
                @"sub\relative-back.cfdw",
                "sub/relative-forward.cfdw",
                work.Replace('\\', '/') + "/absolute-forward.cfdw",
                Path.Combine(work, "absolute-back.cfdw"),
                Path.Combine(spaceDir, "my wing.cfdw"),
                "dir with space/my rel wing.cfdw"
            ];

            foreach (string path in validPaths)
            {
                string seedHash = await SeedAsync("wingfoil-race", path);
                string inspectHash = await InspectHashAsync(path);
                if (inspectHash != seedHash)
                    throw new Exception($"[{path}] definitionHash {inspectHash} != seed surfaceHash {seedHash}");
            }

            // 2. Path in a folder that does not exist: today's behaviour (exit 5, DOC-CONFLICT) for both seed and inspect.
            string[] missingFolderPaths =
            [
                Path.Combine(work, "no-such-folder", "wing.cfdw"),
                "no-such-folder/wing.cfdw"
            ];

            foreach (string missing in missingFolderPaths)
            {
                var (seedExit, seedText) = await RunCliAsync("seed", "--preset", "wingfoil-race", "--acknowledge-flagged", "--out", missing);
                if (seedExit != 5 || CodeOf(seedText) != "DOC-CONFLICT")
                    throw new Exception($"[{missing}] seed expected exit 5 DOC-CONFLICT, got {seedExit}: {seedText}");

                var (inspectExit, inspectText) = await RunCliAsync("inspect", missing, "--json");
                if (inspectExit != 5 || CodeOf(inspectText) != "DOC-CONFLICT")
                    throw new Exception($"[{missing}] inspect expected exit 5 DOC-CONFLICT, got {inspectExit}: {inspectText}");
            }

            // 3. Existing file: today's behaviour (seed overwrites and exits 0; inspect opens the updated project).
            string[] existingPaths =
            [
                Path.Combine(work, "existing-back.cfdw"),
                "sub/existing-rel-fwd.cfdw"
            ];

            foreach (string existing in existingPaths)
            {
                string firstHash = await SeedAsync("downwind", existing);
                string secondHash = await SeedAsync("wingfoil-race", existing);
                if (firstHash == secondHash)
                    throw new Exception($"[{existing}] test fixture error: presets produced identical surfaceHash");
                string inspectHash = await InspectHashAsync(existing);
                if (inspectHash != secondHash)
                    throw new Exception($"[{existing}] inspect after overwrite returned {inspectHash}, expected {secondHash}");
            }

            // 4. Safety refusals in ProjectStore stay intact (exit 3, DOC-UNSUPPORTED-PERSISTENCE).
            foreach (string refused in new[] { ".cfd-reserved.cfdw", "//localhost/share/wing.cfdw" })
            {
                var (exit, text) = await RunCliAsync("inspect", refused, "--json");
                if (exit != 3 || CodeOf(text) != "DOC-UNSUPPORTED-PERSISTENCE")
                    throw new Exception($"[{refused}] expected exit 3 DOC-UNSUPPORTED-PERSISTENCE, got {exit}: {text}");
            }
        }
        finally
        {
            Environment.CurrentDirectory = originalCwd;
            if (work is not null && Directory.Exists(work)) Directory.Delete(work, recursive: true);
        }
    }

    private static async Task CheckTypedPathTableAsync()
    {
        string originalCwd = Environment.CurrentDirectory;
        string? work = null;
        try
        {
            work = TestTemp.NewDirectory("cli-project-path-table-");
            string sub = Path.Combine(work, "sub");
            string spaceDir = Path.Combine(work, "dir with space");
            Directory.CreateDirectory(sub);
            Directory.CreateDirectory(spaceDir);
            Environment.CurrentDirectory = work;

            string rootHash = await SeedAsync("wingfoil-race", "wing.cfdw");
            string subHash = await SeedAsync("wingfoil-race", "sub/wing.cfdw");
            string spaceHash = await SeedAsync("wingfoil-race", "dir with space/my wing.cfdw");
            string workFwd = work.Replace('\\', '/');

            var cases = new (string Path, bool Open, int Exit, string? Code, string? ExpectedHash)[]
            {
                // Allowed forms that must still open.
                ("wing.cfdw", true, 0, null, rootHash),
                ("sub/wing.cfdw", true, 0, null, subHash),
                (@"sub\wing.cfdw", true, 0, null, subHash),
                ("./sub/wing.cfdw", true, 0, null, subHash),
                ("sub/../wing.cfdw", true, 0, null, rootHash),
                ("sub/../sub/wing.cfdw", true, 0, null, subHash),
                (workFwd + "/sub/wing.cfdw", true, 0, null, subHash),
                (workFwd + "/sub/../wing.cfdw", true, 0, null, rootHash),
                ("dir with space/my wing.cfdw", true, 0, null, spaceHash),

                // Refused: trailing dots and spaces in any part.
                ("sub./wing.cfdw", false, 3, "DOC-UNSUPPORTED-PERSISTENCE", null),
                (@"sub.\wing.cfdw", false, 3, "DOC-UNSUPPORTED-PERSISTENCE", null),
                (workFwd + "/sub./wing.cfdw", false, 3, "DOC-UNSUPPORTED-PERSISTENCE", null),
                (Path.Combine(work, "sub.", "wing.cfdw"), false, 3, "DOC-UNSUPPORTED-PERSISTENCE", null),
                ("sub./../wing.cfdw", false, 3, "DOC-UNSUPPORTED-PERSISTENCE", null),
                ("sub /wing.cfdw", false, 3, "DOC-UNSUPPORTED-PERSISTENCE", null),
                (@"sub \wing.cfdw", false, 3, "DOC-UNSUPPORTED-PERSISTENCE", null),
                ("sub /../wing.cfdw", false, 3, "DOC-UNSUPPORTED-PERSISTENCE", null),
                (".../wing.cfdw", false, 3, "DOC-UNSUPPORTED-PERSISTENCE", null),

                // Refused: reserved device names in any part.
                ("CON.cfdw", false, 3, "DOC-UNSUPPORTED-PERSISTENCE", null),
                ("nul.cfdw", false, 3, "DOC-UNSUPPORTED-PERSISTENCE", null),
                ("COM1.cfdw", false, 3, "DOC-UNSUPPORTED-PERSISTENCE", null),
                ("LPT\u00B9.cfdw", false, 3, "DOC-UNSUPPORTED-PERSISTENCE", null),
                ("CON/wing.cfdw", false, 3, "DOC-UNSUPPORTED-PERSISTENCE", null),
                ("CON/../wing.cfdw", false, 3, "DOC-UNSUPPORTED-PERSISTENCE", null),
                ("sub/AUX.dir/wing.cfdw", false, 3, "DOC-UNSUPPORTED-PERSISTENCE", null),

                // Refused: streams (alternate data streams).
                ("wing.cfdw:x", false, 2, "DOC-TYPE", null),
                ("wing.cfdw:x.cfdw", false, 3, "DOC-UNSUPPORTED-PERSISTENCE", null),
                ("sub:x/wing.cfdw", false, 3, "DOC-UNSUPPORTED-PERSISTENCE", null),
                ("sub:x/../wing.cfdw", false, 3, "DOC-UNSUPPORTED-PERSISTENCE", null),

                // Refused: UNC, device, drive-relative, rooted-without-drive, empty segment, .cfd- leaf.
                (@"\\server\share\wing.cfdw", false, 3, "DOC-UNSUPPORTED-PERSISTENCE", null),
                ("//server/share/wing.cfdw", false, 3, "DOC-UNSUPPORTED-PERSISTENCE", null),
                (@"\\?\" + Path.Combine(work, "wing.cfdw"), false, 3, "DOC-UNSUPPORTED-PERSISTENCE", null),
                ("//?/" + workFwd + "/wing.cfdw", false, 3, "DOC-UNSUPPORTED-PERSISTENCE", null),
                (@"\\.\" + Path.Combine(work, "wing.cfdw"), false, 3, "DOC-UNSUPPORTED-PERSISTENCE", null),
                ("//./" + workFwd + "/wing.cfdw", false, 3, "DOC-UNSUPPORTED-PERSISTENCE", null),
                (work[0] + ":wing.cfdw", false, 3, "DOC-UNSUPPORTED-PERSISTENCE", null),
                ("/sub/wing.cfdw", false, 3, "DOC-UNSUPPORTED-PERSISTENCE", null),
                (@"\sub\wing.cfdw", false, 3, "DOC-UNSUPPORTED-PERSISTENCE", null),
                ("sub//wing.cfdw", false, 3, "DOC-UNSUPPORTED-PERSISTENCE", null),
                (".cfd-reserved.cfdw", false, 3, "DOC-UNSUPPORTED-PERSISTENCE", null)
            };

            var mismatches = new List<string>();
            foreach (var row in cases)
            {
                var (exit, text) = await RunCliAsync("inspect", row.Path, "--json");
                if (row.Open)
                {
                    if (exit != 0)
                    {
                        mismatches.Add($"[{row.Path}] expected open (0), got exit {exit} code={CodeOf(text)}");
                        continue;
                    }
                    using var doc = JsonDocument.Parse(text);
                    string? hash = doc.RootElement.GetProperty("definitionHash").GetString();
                    if (hash != row.ExpectedHash)
                        mismatches.Add($"[{row.Path}] definitionHash {hash} != expected {row.ExpectedHash}");
                }
                else
                {
                    string? code = CodeOf(text);
                    if (exit != row.Exit || code != row.Code)
                        mismatches.Add($"[{row.Path}] expected refuse ({row.Exit}, {row.Code}), got ({exit}, {code})");
                }
            }
            if (mismatches.Count > 0)
                throw new Exception($"{mismatches.Count}/{cases.Length} failed:\n" + string.Join("\n", mismatches));
        }
        finally
        {
            Environment.CurrentDirectory = originalCwd;
            if (work is not null && Directory.Exists(work)) Directory.Delete(work, recursive: true);
        }
    }

    private static async Task CheckInspectOptimizationsCancelledAsync()
    {
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        foreach (string badPath in new[] { "sub./wing.cfdw", "//server/share/wing.cfdw", "bad\0path.cfdw" })
        {
            var output = new StringWriter();
            int exit = await Cli.RunAsync(["inspect", badPath, "--optimizations"], output, cancelled.Token);
            string text = output.ToString();
            if (exit != 130 || CodeOf(text) != "DOC-CANCELLED")
                throw new Exception($"[{badPath}] cancelled inspect --optimizations expected exit 130 DOC-CANCELLED, got {exit}: {text}");
        }
    }

    private static async Task CheckOtherVerbsPathsAsync()
    {
        string originalCwd = Environment.CurrentDirectory;
        string? work = null;
        try
        {
            work = TestTemp.NewDirectory("cli-project-path-verbs-");
            string sub = Path.Combine(work, "sub");
            Directory.CreateDirectory(sub);
            var host = new AnalysisHost(new CliFakeWing(), CliFakeWing.Water);
            Environment.CurrentDirectory = work;
            string relFwd = "sub/wing.cfdw";
            string absFwd = work.Replace('\\', '/') + "/sub/wing.cfdw";
            await SeedAsync("wingfoil-race", relFwd);

            foreach (string path in new[] { relFwd, absFwd })
            {
                string datOut = Path.Combine(work, $"out-{Guid.NewGuid():N}.dat");
                foreach (var (label, args, useHost) in new (string Label, string[] Args, bool UseHost)[]
                {
                    ("inspect --runs", ["inspect", path, "--runs"], false),
                    ("inspect --sweeps", ["inspect", path, "--sweeps"], true),
                    ("inspect --optimizations", ["inspect", path, "--optimizations"], false),
                    ("analyse", ["analyse", path, "--op", "{\"speed\":5.14444,\"alphaDeg\":3}"], true),
                    ("sweep preview", ["sweep", "preview", path, "--grid", "{\"speedsMs\":[5],\"anglesDeg\":[3]}"], true),
                    ("optimize preview", ["optimize", "preview", path], true),
                    ("export", ["export", path, "--format", "dat", "--out", datOut], false),
                    ("notebook inspect", ["notebook", "inspect", path, "--json"], false),
                    ("cfd-run status", ["cfd-run", "status", path, "--json"], false),
                    ("results inspect", ["results", "inspect", path, "--json"], false),
                    ("studio inspect", ["studio", "inspect", path, "--json"], false)
                })
                {
                    var (exit, text) = await RunCliAsync(args, useHost ? host : null);
                    if (exit != 0)
                        throw new Exception($"[{label}] on '{path}' returned exit {exit}: {text}");
                }
            }
        }
        finally
        {
            Environment.CurrentDirectory = originalCwd;
            if (work is not null && Directory.Exists(work)) Directory.Delete(work, recursive: true);
        }
    }

    private static async Task<string> SeedAsync(string preset, string outPath)
    {
        var (exit, text) = await RunCliAsync("seed", "--preset", preset, "--acknowledge-flagged", "--out", outPath);
        if (exit != 0) throw new Exception($"seed --out '{outPath}' failed ({exit}): {text}");
        using var doc = JsonDocument.Parse(text);
        return doc.RootElement.GetProperty("surfaceHash").GetString()!;
    }

    private static async Task<string> InspectHashAsync(string path)
    {
        var (exit, text) = await RunCliAsync("inspect", path, "--json");
        if (exit != 0) throw new Exception($"inspect '{path}' failed ({exit}): {text}");
        using var doc = JsonDocument.Parse(text);
        return doc.RootElement.GetProperty("definitionHash").GetString()!;
    }

    private static async Task<(int Exit, string Output)> RunCliAsync(params string[] args) =>
        await RunCliAsync(args, host: null);

    private static async Task<(int Exit, string Output)> RunCliAsync(string[] args, AnalysisHost? host)
    {
        var output = new StringWriter();
        int exit = await Cli.RunAsync(args, output, CancellationToken.None, host);
        return (exit, output.ToString());
    }

    private static string? CodeOf(string json)
    {
        using var doc = JsonDocument.Parse(json);
        return doc.RootElement.TryGetProperty("code", out var el) ? el.GetString() : null;
    }
}
