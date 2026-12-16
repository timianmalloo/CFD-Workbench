using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using CfdWorkbench.Core.CfdRun;

namespace CfdWorkbench.Analysis.CfdRun;

/// <summary>
/// The run-folder retention rule (Ruling 333 D6, FR-080). The newest <see cref="KeepNewestPerWing"/> runs of each wing, any run that
/// may still be going and every run of an unfinished study are kept whole. Above <see cref="CapBytes"/> the other runs lose their mesh
/// and field directories, oldest first, until the root fits. Both numbers are provisional (D6; Wave 2 revisits the cap).
/// </summary>
/// <param name="ActiveWithin">
/// A run folder with a write inside this window counts as running. assume: a run folder does not say whether its solver is alive, so
/// recent writing stands in (the solver writes its log every iteration; the longest quiet step is the mesh build, minutes).
/// Confirm by: a run with a marker the pipeline removes when it ends. If false, a stalled run for this long is trimmed.
/// </param>
public sealed record CfdRetentionPolicy(
    int KeepNewestPerWing = 3,
    long CapBytes = 20L * 1024 * 1024 * 1024,
    TimeSpan? ActiveWithin = null)
{
    public TimeSpan ActiveWindow => ActiveWithin ?? TimeSpan.FromHours(3);
}

/// <summary>One run folder that lost its mesh and field directories; <paramref name="WingKept"/> is true when the second pass took a run kept as its wing's newest.</summary>
public sealed record CfdRunTrim(string Folder, long BytesFreed, bool WingKept = false);

/// <summary>What a retention pass did. <see cref="Statement"/> is the plain-words line a run's stream shows (COPY-1141), null when nothing was removed.</summary>
public sealed record CfdRetentionReport(IReadOnlyList<CfdRunTrim> Trimmed, long BytesBefore, long BytesAfter, long CapBytes, string? Statement)
{
    public long BytesFreed => BytesBefore - BytesAfter;
}

/// <summary>
/// Applies <see cref="CfdRetentionPolicy"/> to a runs root. It removes only the mesh and field directories of a case
/// (<c>constant/polyMesh</c>, <c>processor*</c>, numbered time directories and the raw velocity sample); the manifest, the logs, the rest of <c>postProcessing</c>, the
/// staged inputs and the flow bundle stay. The root is a parameter: checks pass a temporary one and never the real
/// <c>%LOCALAPPDATA%</c> root.
/// </summary>
public static class CfdRunRetention
{
    /// <summary>
    /// A run folder's own name: UTC start and 8 hex digits (<see cref="LocalCfdRunSubstrateFactory"/>). Anything else in the root is
    /// not ours and is never touched.
    /// </summary>
    private static readonly Regex RunFolderName = new(@"^\d{8}T\d{6}Z-[0-9a-f]{8}$", RegexOptions.CultureInvariant);

    /// <summary>
    /// A study's mark in a run folder (StudioStudyMark; the sweep runs one case per run folder): <c>{"studyId":"...","caseIndex":0,"finished":false}</c>.
    /// <c>finished</c> is per folder, not per study: false while that case's attempt has no terminal fact in the study's ledger, true once it
    /// has one (Ruling 348: a cancelled case, or an abandoned one after a clean orphan scan, is finished too). No file means the run is in no
    /// study. A file that cannot be read keeps the run:
    /// assume: an unreadable mark is an unfinished study (the safe, reversible side); a sweep that writes another shape is a seam.
    /// </summary>
    public const string StudyMarkerFile = "cfdw-study.json";

    public static CfdRetentionReport Apply(string runsRoot, CfdRetentionPolicy policy, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(runsRoot);
        ArgumentNullException.ThrowIfNull(policy);
        if (!Directory.Exists(runsRoot)) return new CfdRetentionReport([], 0, 0, policy.CapBytes, null);

        var runs = new List<RunFolder>();
        foreach (string path in Directory.EnumerateDirectories(runsRoot).OrderBy(p => Path.GetFileName(p), StringComparer.Ordinal))
        {
            string name = Path.GetFileName(path);
            if (!RunFolderName.IsMatch(name) || IsLink(path)) continue;
            runs.Add(Describe(path, now, policy));
        }

        long before = runs.Sum(r => r.Bytes);
        var kept = new HashSet<string>(StringComparer.Ordinal);
        foreach (var r in runs.Where(r => r.Active || r.InUnfinishedStudy || r.WingId is null)) kept.Add(r.Path);
        foreach (var wing in runs.Where(r => r.WingId is not null).GroupBy(r => r.WingId))
            foreach (var r in wing.OrderByDescending(r => Path.GetFileName(r.Path), StringComparer.Ordinal).Take(policy.KeepNewestPerWing))
                kept.Add(r.Path);

        var trimmed = new List<CfdRunTrim>();
        long total = before;
        // First pass: runs nothing protects. Second pass (Ruling 335), only while the root is still above the cap: the runs kept as
        // their wing's newest too, oldest first, but never a run in progress, a run of an unfinished study, or the newest
        // FloorNewestRuns runs overall. Every edit of a wing is a new foil hash, so "newest per wing" alone does not bound the disk.
        var floor = new HashSet<string>(runs.TakeLast(FloorNewestRuns).Select(r => r.Path), StringComparer.Ordinal);
        foreach (bool secondPass in new[] { false, true })
        {
            foreach (var r in runs)   // oldest first: the folder name starts with its UTC start
            {
                if (total <= policy.CapBytes) break;
                bool protectedNow = secondPass
                    ? r.Active || r.InUnfinishedStudy || floor.Contains(r.Path)
                    : kept.Contains(r.Path);
                if (protectedNow || r.HeavyDirectories.Count == 0 || trimmed.Any(t => t.Folder == Path.GetFileName(r.Path))) continue;
                long freed = 0;
                foreach (string dir in r.HeavyDirectories)
                    freed += TryDelete(dir);
                if (freed > 0)
                {
                    total -= freed;
                    trimmed.Add(new CfdRunTrim(Path.GetFileName(r.Path), freed, WingKept: secondPass));
                }
            }
        }

        return new CfdRetentionReport(trimmed, before, total, policy.CapBytes, trimmed.Count == 0 ? null : Statement(trimmed, total, policy.CapBytes));
    }

    /// <summary>The runs the second pass never trims, newest overall. Provisional with the 3 and 20 GB rule (Ruling 335).</summary>
    public const int FloorNewestRuns = 3;

    /// <summary>COPY-1141: the size freed, how many runs, what stays, and the total now; COPY-1143 when kept runs were trimmed too; COPY-1142 when still above.</summary>
    internal static string Statement(IReadOnlyList<CfdRunTrim> trimmed, long totalAfter, long capBytes)
    {
        long freed = trimmed.Sum(t => t.BytesFreed);
        string runs = trimmed.Count == 1 ? "1 earlier run" : string.Create(CultureInfo.InvariantCulture, $"{trimmed.Count} earlier runs");
        string text = string.Create(CultureInfo.InvariantCulture,
            $"Freed {Size(freed)} by removing the mesh and flow fields of {runs}. Their records, logs and results stay. Run folders now hold {Size(totalAfter)} (limit {Size(capBytes)}).");   // COPY-1141
        if (trimmed.Any(t => t.WingKept))
            text += " Runs that were the newest of their wing were trimmed too, because the limit was still passed.";   // COPY-1143
        return totalAfter > capBytes
            ? text + string.Create(CultureInfo.InvariantCulture, $" Still above the limit: the {FloorNewestRuns} newest runs, and any run in progress, are kept whole.")   // COPY-1142
            : text;
    }

    private static string Size(long bytes) => string.Create(CultureInfo.InvariantCulture, $"{bytes / (1024.0 * 1024 * 1024):0.0} GB");

    private sealed record RunFolder(string Path, long Bytes, string? WingId, bool Active, bool InUnfinishedStudy, IReadOnlyList<string> HeavyDirectories);

    private static RunFolder Describe(string path, DateTimeOffset now, CfdRetentionPolicy policy)
    {
        var cases = CaseFolders(path);
        string? wing = null;
        var heavy = new List<string>();
        bool active = IsRecent(path, now, policy.ActiveWindow);
        bool study = StudyUnfinished(path);
        foreach (string caseDir in cases)
        {
            wing ??= WingId(caseDir);
            heavy.AddRange(HeavyDirectories(caseDir));
            active |= IsRecent(caseDir, now, policy.ActiveWindow)
                || new DirectoryInfo(caseDir).EnumerateFileSystemInfos().Any(e => IsRecent(e.FullName, now, policy.ActiveWindow));
            study |= StudyUnfinished(caseDir);
        }
        return new RunFolder(path, Bytes(path), wing, active, study, heavy);
    }

    /// <summary>
    /// The staged case folders of a run folder. The launcher stages <c>&lt;run folder&gt;/runs/&lt;runKey&gt;</c> (SolverLauncher.cs:156, 194), and a
    /// real run has been seen one level deeper (<c>runs/runs/&lt;runKey&gt;</c>), so a case is found by what it holds, not by its depth:
    /// the first folder below the run folder, at most 4 deep, with a <c>constant</c> or <c>system</c> folder. Dot-folders (<c>.home</c>)
    /// and links are not entered.
    /// </summary>
    private static List<string> CaseFolders(string runFolder)
    {
        var found = new List<string>();
        void Walk(string dir, int depth)
        {
            if (depth > 0 && (Directory.Exists(System.IO.Path.Combine(dir, "constant")) || Directory.Exists(System.IO.Path.Combine(dir, "system"))))
            {
                found.Add(dir);
                return;
            }
            if (depth >= 4) return;
            foreach (string sub in Directory.EnumerateDirectories(dir))
                if (!System.IO.Path.GetFileName(sub).StartsWith('.') && !IsLink(sub)) Walk(sub, depth + 1);
        }
        Walk(runFolder, 0);
        return found;
    }

    /// <summary>
    /// The wing a case belongs to: the SHA-256 of its staged foil source (<see cref="StructuredCase.FoilPath"/>), the same for every
    /// speed and angle of one design. A case with no staged foil (the 2D section case) has no wing and is kept whole: its mesh is
    /// small. assume: the foil bytes identify the wing; a later revision of the same wing counts as another wing.
    /// </summary>
    private static string? WingId(string caseDir)
    {
        string foil = System.IO.Path.Combine(caseDir, StructuredCase.FoilPath.Replace('/', System.IO.Path.DirectorySeparatorChar));
        if (!File.Exists(foil)) return null;
        try
        {
            using var stream = new FileStream(foil, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
            return Convert.ToHexString(SHA256.HashData(stream));
        }
        catch (IOException) { return null; }
        catch (UnauthorizedAccessException) { return null; }
    }

    /// <summary>
    /// Mesh and field directories of a case: <c>constant/polyMesh</c>, <c>processor*</c>, directories named by a time (0, 100, 1e-05),
    /// and the raw velocity sample <c>postProcessing/flowField</c>, which the flow bundle holds reduced (Ruling 334, Ruling 335). The
    /// rest of <c>postProcessing</c> stays.
    /// </summary>
    internal static IEnumerable<string> HeavyDirectories(string caseDir)
    {
        string poly = System.IO.Path.Combine(caseDir, "constant", "polyMesh");
        if (Directory.Exists(poly) && !IsLink(poly)) yield return poly;
        string sample = System.IO.Path.Combine(caseDir, "postProcessing", FlowFieldSampling.SampleObject);
        if (Directory.Exists(sample) && !IsLink(sample)) yield return sample;
        foreach (string dir in Directory.EnumerateDirectories(caseDir))
        {
            string name = System.IO.Path.GetFileName(dir);
            if (IsLink(dir)) continue;
            if (Regex.IsMatch(name, @"^processor\d+$", RegexOptions.CultureInvariant)
                || (double.TryParse(name, NumberStyles.Float, CultureInfo.InvariantCulture, out double t) && double.IsFinite(t)))
                yield return dir;
        }
    }

    private static bool StudyUnfinished(string folder)
    {
        string marker = System.IO.Path.Combine(folder, StudyMarkerFile);
        if (!File.Exists(marker)) return false;
        try
        {
            using var stream = new FileStream(marker, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
            using var doc = JsonDocument.Parse(stream);
            return !(doc.RootElement.ValueKind == JsonValueKind.Object
                && doc.RootElement.TryGetProperty("finished", out var finished) && finished.ValueKind == JsonValueKind.True);
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException)
        {
            return true;
        }
    }

    private static bool IsRecent(string path, DateTimeOffset now, TimeSpan window)
    {
        try
        {
            var written = Directory.Exists(path) ? Directory.GetLastWriteTimeUtc(path) : File.GetLastWriteTimeUtc(path);
            return now - new DateTimeOffset(written, TimeSpan.Zero) < window;
        }
        catch (IOException) { return true; }   // a path that cannot be read counts as in use
    }

    private static long Bytes(string folder)
    {
        long total = 0;
        var options = new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint, IgnoreInaccessible = true };
        foreach (var file in new DirectoryInfo(folder).EnumerateFiles("*", options))
        {
            try { total += file.Length; }
            catch (IOException) { }   // a file that vanished while counting is no longer there to free
        }
        return total;
    }

    /// <summary>Deletes one heavy directory and returns the bytes it held; 0 when it could not be removed (in use, no access).</summary>
    private static long TryDelete(string directory)
    {
        long size = Bytes(directory);
        try
        {
            Directory.Delete(directory, recursive: true);
            return size;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return Directory.Exists(directory) ? 0 : size;
        }
    }

    private static bool IsLink(string path) => new DirectoryInfo(path).Attributes.HasFlag(FileAttributes.ReparsePoint);
}
