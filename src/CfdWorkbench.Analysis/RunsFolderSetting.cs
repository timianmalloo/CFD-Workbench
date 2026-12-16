using System.Text.Json;
using CfdWorkbench.Analysis.CfdRun;
using CfdWorkbench.Analysis.SolverSetup;
using CfdWorkbench.Core;

namespace CfdWorkbench.Analysis;

/// <summary>The runs folder a run would use now: the folder, whether it is the default one, and why a remembered choice was not used.</summary>
/// <param name="Problem">Set when a remembered choice exists but cannot be read; the default folder is then used.</param>
public sealed record RunsFolderState(string Folder, bool IsDefault, string? Problem = null);

/// <summary>
/// The runs folder chosen in the app and remembered (FR-117, Ruling 344 item 5): one small file, <c>runs-folder.json</c>, in the app's own
/// folder (<c>%LOCALAPPDATA%\CFD Workbench</c>). The folder it names is the product's runs root, so Ruling 333 D6's retention applies to it,
/// and every surface that starts a run without naming a folder reads it (Studio in the window and on the command line, the Run area, the
/// guided check). With no choice the root is <see cref="LocalCfdRunSubstrateFactory.DefaultRunsRoot"/>'s folder. A choice OpenFOAM cannot
/// name is refused when chosen (<see cref="RunSetupRefusals.RefusedCharacter"/>) and is never remembered.
/// </summary>
/// <remarks>
/// One record is exactly the person's current choice; a new choice replaces it (a preference, as the display settings are: no past run
/// reads it, because each run's record keeps its own folder). Reads never cache, so every surface sees a choice the moment it is made.
/// </remarks>
public sealed class RunsFolderSetting
{
    public const string FileName = "runs-folder.json";
    private const int SchemaVersion = 1;

    /// <summary>The code of a write refused in a test harness (the real remembered folder is never changed by a check).</summary>
    public const string HarnessWriteCode = "CFD-TEST-REAL-RUNS-FOLDER";

    public RunsFolderSetting(string appRoot)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(appRoot);
        AppRoot = Path.GetFullPath(appRoot);
    }

    /// <summary>The app's own folder the choice is kept in.</summary>
    public string AppRoot { get; }

    public string FilePath => Path.Combine(AppRoot, FileName);

    /// <summary>The runs root with no choice: <c>cfd-runs</c> in the app's folder (for the product, the default it has always been).</summary>
    public string DefaultFolder => Path.Combine(AppRoot, "cfd-runs");

    /// <summary>The app's real folder: the one every product surface reads.</summary>
    public static string ProductAppRoot() => SetupExecutorOptions.DefaultAppRoot();

    /// <summary>
    /// The setting product surfaces use. The Desktop harness points it at a scratch folder at its entry, as it swaps in a factory with no
    /// real solver; the Analysis and Cli harnesses arm <see cref="RealSolverGuard"/>, under which a write to the real folder is refused.
    /// </summary>
    public static Func<RunsFolderSetting> NewProduct { get; set; } = () => new RunsFolderSetting(ProductAppRoot());

    public static RunsFolderSetting Product() => NewProduct();

    /// <summary>The folder runs go to now. A remembered file that cannot be read falls back to the default and says so.</summary>
    public RunsFolderState Read()
    {
        string? chosen;
        try
        {
            if (!File.Exists(FilePath)) return new RunsFolderState(DefaultFolder, true);
            // Read and delete sharing, so a choice being written (temp file, then replace) is never blocked by a reader (READER-SHARE).
            using var stream = new FileStream(FilePath, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
            using var doc = JsonDocument.Parse(stream);
            chosen = doc.RootElement.TryGetProperty("folder", out var f) && f.ValueKind == JsonValueKind.String ? f.GetString() : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            return new RunsFolderState(DefaultFolder, true, e.GetType().Name);
        }
        if (chosen is not { Length: > 0 } || !Path.IsPathFullyQualified(chosen)) return new RunsFolderState(DefaultFolder, true, "no folder in " + FileName);
        // The place rule (Security lens C1): a record naming a network, device or WSL path, or one with "..", is not used.
        string full = Path.GetFullPath(chosen);
        if (!RunSetupRefusals.IsOnALocalDrive(chosen, full)) return new RunsFolderState(DefaultFolder, true, "the folder in " + FileName + " is not on a drive of this computer");
        return new RunsFolderState(full, string.Equals(full, DefaultFolder, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Remembers <paramref name="folder"/> as the runs folder, or returns why not (nothing is then written): a folder OpenFOAM cannot name
    /// (Ruling 344, checked when chosen, not only at a run's start), or one that is not a full path.
    /// </summary>
    public string? Choose(string folder)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(folder);
        GuardHarness();
        if (!Path.IsPathFullyQualified(folder)) return RunsFolderNotFull;
        // The folder as given, so the place rule sees a ".." before the full path resolves it.
        if (RunSetupRefusals.RunsFolderRefusal(folder, RunsFolderChoice.Chosen) is { } refused) return refused;
        string full = Path.GetFullPath(folder);
        Write(JsonSerializer.SerializeToUtf8Bytes(new { schemaVersion = SchemaVersion, folder = full }));
        return null;
    }

    /// <summary>Forgets the choice: runs go to the default folder again.</summary>
    public void UseDefault()
    {
        GuardHarness();
        if (File.Exists(FilePath)) File.Delete(FilePath);
    }

    public const string RunsFolderNotFull = "Choose a folder with its full path, starting with a drive letter."; // COPY-1296

    private void Write(byte[] bytes)
    {
        GuardHarness();
        Directory.CreateDirectory(AppRoot);
        string temp = FilePath + ".tmp";
        File.WriteAllBytes(temp, bytes);
        File.Move(temp, FilePath, overwrite: true);
    }

    /// <summary>An armed harness (Analysis, Cli) never changes the real remembered folder; a live opt-in does not lift this.</summary>
    private void GuardHarness()
    {
        if (RealSolverGuard.Armed && string.Equals(AppRoot, Path.GetFullPath(ProductAppRoot()), StringComparison.OrdinalIgnoreCase))
            throw new ContractError(HarnessWriteCode, "A test harness may not change the real remembered runs folder; give the setting a scratch folder.");
    }
}
