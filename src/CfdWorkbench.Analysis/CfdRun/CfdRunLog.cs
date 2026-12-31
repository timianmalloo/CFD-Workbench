using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using CfdWorkbench.Core;
using CfdWorkbench.Core.CfdRun;

namespace CfdWorkbench.Analysis.CfdRun;

/// <summary>What a case folder's run log says (docs/design/cfd-run-start-record.md, section 3). The first that fits, in this order.</summary>
public enum CfdRunLogState
{
    /// <summary>The folder has no log: a run from before it was written.</summary>
    NoRecord,
    /// <summary>The log could not be opened or read, so nothing is known.</summary>
    CannotTell,
    /// <summary>Another handle owns the log: its run, or an act on the folder, goes on.</summary>
    InFlight,
    /// <summary>A line of a later schema version. Never written, never read as nothing.</summary>
    Newer,
    Damaged,
    /// <summary>A run started and nothing says that its work ended.</summary>
    Interrupted,
    /// <summary>An interrupted run that the person acknowledged. Never shown as finished.</summary>
    Closed,
    Ended
}

/// <summary>One run as its lines tell it. <paramref name="DesignName"/>, <paramref name="EndState"/> and <paramref name="EndCode"/> are copies made when the line was written.</summary>
public sealed record CfdLoggedRun(
    string RunId, DateTimeOffset StartedAtUtc, string RunKey, string AcceptedId, string SurfaceHash, string Distro, string? DesignName,
    string? EndState = null, string? EndCode = null, string? UnconfirmedStep = null, bool Closed = false)
{
    public bool Interrupted => EndState is null && !Closed;
}

/// <param name="Torn">The last line has no line end: a write was cut off. Nothing is appended to such a log.</param>
/// <param name="Problem">What is wrong with a log that is damaged, newer or cannot be read.</param>
/// <param name="Places">
/// Of a damaged log only: where each run in it was started, as far as its start line still says (the distro and the run key). Empty when no
/// step had started. Null when a line may hide a start, so nobody can say where to look for a process.
/// </param>
public sealed record CfdRunLogReading(
    string CaseDirectory, CfdRunLogState State, IReadOnlyList<CfdLoggedRun> Runs, bool Torn = false, string? Problem = null, IReadOnlyList<CfdLoggedRun>? Places = null)
{
    /// <summary>Retention may trim the folder: it has no log, or every run in the log has ended or was closed.</summary>
    public bool Free => State is CfdRunLogState.NoRecord or CfdRunLogState.Closed or CfdRunLogState.Ended;
}

/// <summary>
/// The append-only log of the runs of one case folder (FR-197, Rulings 377 and 414; docs/design/cfd-run-start-record.md). One line is one
/// lifecycle event of one run. The owner is the holder of one byte-range lock far past the end of the file: Windows drops it when the
/// process ends. A reader takes no lock; it sees the owner because the read of the locked byte is refused.
/// </summary>
public static class CfdRunLog
{
    public const string FileName = "cfdw-run-log.jsonl";
    public const int SchemaVersion = 1;
    public const string StartRecordCode = "CFD-START-RECORD", InUseCode = "CFD-RUN-LOG-IN-USE", UnusableCode = "CFD-RUN-LOG-UNUSABLE";

    internal const long LockOffset = 1L << 62;
    private const int LockViolation = unchecked((int)0x80070021);
    private static readonly Regex RankFolder = new(@"^processors?\d+$", RegexOptions.CultureInvariant);
    private const string LineStart = "{\"schemaVersion\":1,", FirstLine = LineStart + "\"event\":\"started\",";
    private static readonly Regex VersionStart = new(@"^\{""schemaVersion"":(\d+)", RegexOptions.CultureInvariant);

    public static string PathOf(string caseDirectory) => Path.Combine(caseDirectory, FileName);

    /// <summary>
    /// The case folders at or below <paramref name="root"/> that have a log, in ordinal order. Links, dot-folders and the rank folders
    /// of a case (thousands of folders) are not entered. The person chooses the root: it can hold folders of any name, and a case can be one
    /// itself, so the search goes on below a case, five folders deep again.
    /// </summary>
    public static IReadOnlyList<string> CaseFolders(string root)
    {
        var found = new List<string>();
        void Walk(string dir, int depth)
        {
            bool logged = File.Exists(PathOf(dir)), isCase = logged || File.Exists(Path.Combine(dir, "system", "controlDict"));
            if (logged) found.Add(dir);
            if (isCase) depth = 0;
            if (depth >= 5) return;
            foreach (string sub in Directory.EnumerateDirectories(dir))
                if (!Path.GetFileName(sub).StartsWith('.') && !(isCase && RankFolder.IsMatch(Path.GetFileName(sub))) && !new DirectoryInfo(sub).Attributes.HasFlag(FileAttributes.ReparsePoint)) Walk(sub, depth + 1);
        }
        if (Directory.Exists(root)) Walk(root, 0);
        found.Sort(StringComparer.Ordinal);
        return found;
    }

    /// <summary>
    /// A run log stands somewhere below <paramref name="folder"/>, whatever the folders between are called. Asked before a folder is removed whole,
    /// so a folder that cannot be searched counts as one that holds a log. Links are not followed, as a removal does not follow them.
    /// </summary>
    internal static bool AnyBelow(string folder)
    {
        try { return Directory.EnumerateFiles(folder, FileName, new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint, IgnoreInaccessible = false }).Any(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return true; }
    }

    /// <summary>
    /// The nearest folder, from <paramref name="folder"/> upwards, that is a case, and the file that says so: a controlDict, or a run log
    /// in which a run started. Null when there is none. A log alone in which none ever did, as an empty one, makes no case, so a stray file in a
    /// high folder locks nobody out. <c>Unclear</c>: the log alone says it and cannot be read, so it may be stray too.
    /// </summary>
    public static (string Folder, string Mark, bool Unclear)? CaseAbove(string folder)
    {
        for (string? at = folder; at is not null; at = Path.GetDirectoryName(at))
        {
            const string controlDict = "system/controlDict";
            if (File.Exists(Path.Combine(at, controlDict))) return (at, controlDict, false);
            var log = Read(at);
            if (log.State != CfdRunLogState.NoRecord && log is not { State: CfdRunLogState.Damaged, Places.Count: 0 })
                return (at, FileName, log.State is CfdRunLogState.Damaged or CfdRunLogState.Newer or CfdRunLogState.CannotTell);
        }
        return null;
    }

    private const int SharingViolation = unchecked((int)0x80070020), ReadTries = 10;
    private static readonly TimeSpan ReadPause = TimeSpan.FromMilliseconds(100);

    /// <summary>
    /// The one open of the log for reading. A virus scanner or a viewer can keep it for a moment, so a sharing refusal is tried again for a second;
    /// any other failure is given at once.
    /// </summary>
    internal static FileStream OpenToRead(string caseDirectory)
    {
        for (int i = 1; ; i++)
        {
            try { return new FileStream(PathOf(caseDirectory), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1); }
            catch (IOException e) when (e.HResult == SharingViolation && i < ReadTries) { Thread.Sleep(ReadPause); }
        }
    }

    /// <summary>Reads the log of a case folder, taking no lock and blocking no writer. The answer is advice: an act judges again under its own hold.</summary>
    public static CfdRunLogReading Read(string caseDirectory)
    {
        try
        {
            using var stream = OpenToRead(caseDirectory);
            bool owned = false;
            try { _ = RandomAccess.Read(stream.SafeFileHandle, new byte[1], LockOffset); }
            catch (IOException e) when (e.HResult == LockViolation) { owned = true; }
            var judged = Judge(caseDirectory, ReadAll(stream));
            return owned ? judged with { State = CfdRunLogState.InFlight, Problem = null } : judged;
        }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException) { return new CfdRunLogReading(caseDirectory, CfdRunLogState.NoRecord, []); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return new CfdRunLogReading(caseDirectory, CfdRunLogState.CannotTell, [], Problem: "the file cannot be read");
        }
    }

    /// <summary>The log of the folder has a line with this run id, also when the log is damaged or newer: a person names the run by it.</summary>
    internal static bool Names(string caseDirectory, string runId)
    {
        try
        {
            using var stream = OpenToRead(caseDirectory);
            return Encoding.UTF8.GetString(ReadAll(stream)).Contains("\"runId\":\"" + runId + "\"", StringComparison.Ordinal);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }

    internal static byte[] ReadAll(FileStream stream)
    {
        byte[] bytes = new byte[RandomAccess.GetLength(stream.SafeFileHandle)];
        int read = 0;
        while (read < bytes.Length && RandomAccess.Read(stream.SafeFileHandle, bytes.AsSpan(read), read) is var n and > 0) read += n;
        return bytes[..read];
    }

    /// <summary>The state of the lines alone, without who holds the file.</summary>
    internal static CfdRunLogReading Judge(string caseDirectory, byte[] bytes)
    {
        string text = Encoding.UTF8.GetString(bytes);
        string[] parts = text.Split('\n');
        string[] whole = parts[..^1];
        string rest = parts[^1];   // what follows the last line end: nothing, or a line that was cut off
        bool torn = rest.Length > 0;
        foreach (string line in parts)
            if (VersionStart.Match(line) is { Success: true } v && (v.Groups[1].Length > 9 || int.Parse(v.Groups[1].ValueSpan, CultureInfo.InvariantCulture) > SchemaVersion))
                return new CfdRunLogReading(caseDirectory, CfdRunLogState.Newer, [], torn, "a later version of the program wrote it");

        var runs = new List<CfdLoggedRun>();
        CfdRunLogReading Damaged(string what) => new(caseDirectory, CfdRunLogState.Damaged, runs, torn, what, PlacesOf(whole, rest, Path.GetFileName(Path.TrimEndingDirectorySeparator(caseDirectory))));
        if (torn && !rest.StartsWith(LineStart, StringComparison.Ordinal)) return Damaged("its last line is not one of its own");
        foreach (string line in whole)
            if (!Apply(runs, line, Path.GetFileName(Path.TrimEndingDirectorySeparator(caseDirectory)))) return Damaged($"line {Array.IndexOf(whole, line) + 1} cannot be read or is out of order");
        if (runs.Count == 0) return Damaged("it has no whole start line");
        var state = runs.Any(r => r.Interrupted) ? CfdRunLogState.Interrupted : runs.Any(r => r.EndState is null) ? CfdRunLogState.Closed : CfdRunLogState.Ended;
        return new CfdRunLogReading(caseDirectory, state, runs, torn);
    }

    /// <summary>
    /// The places of a damaged log, or null. A line that was cut off hides no start: a step starts only after its line is whole on the disk.
    /// Any other line counts as no start only when it can be read and says so. A start whose run key is not the folder's name is no place either:
    /// one of the two was changed, and a scan for the wrong one finds nothing beside a solver that lives.
    /// </summary>
    private static List<CfdLoggedRun>? PlacesOf(string[] whole, string rest, string folder)
    {
        if (!rest.StartsWith(LineStart, StringComparison.Ordinal) && !LineStart.StartsWith(rest, StringComparison.Ordinal)) return null;
        if (whole.Length == 0 && !rest.StartsWith(FirstLine, StringComparison.Ordinal) && !FirstLine.StartsWith(rest, StringComparison.Ordinal)) return null;   // not the first start line
        var places = new List<CfdLoggedRun>();
        foreach (string line in whole)
        {
            try
            {
                using var doc = JsonDocument.Parse(line);
                string Text(string name) => doc.RootElement.GetProperty(name).GetString() is { Length: > 0 } value ? value : throw new JsonException(name);
                if (Text("event") != "started")
                {
                    if (places.Count == 0) return null;   // the start line that it belongs to is gone
                    continue;
                }
                if (Text("runKey") != folder) return null;
                places.Add(new CfdLoggedRun("", default, folder, "", "", Text("distro"), null));
            }
            catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException) { return null; }
        }
        return places;
    }

    /// <summary>Folds one whole line in; false when it is not a line of version 1, or breaks the order of a run's lines.</summary>
    private static bool Apply(List<CfdLoggedRun> runs, string line, string folder)
    {
        try
        {
            using var doc = JsonDocument.Parse(line);
            var root = doc.RootElement;
            string Text(string name) => root.GetProperty(name).GetString() is { Length: > 0 } value ? value : throw new JsonException(name);
            string? Optional(string name) => root.GetProperty(name).GetString();
            if (root.GetProperty("schemaVersion").GetInt32() != SchemaVersion) return false;
            string kind = Text("event"), runId = Text("runId");
            NativeProject.Uuid(runId);
            var at = root.GetProperty("atUtc").GetDateTimeOffset();
            int i = runs.FindIndex(r => r.RunId == runId);
            if (kind == "started")
            {
                _ = Text("caseModelHash");
                _ = Text("meshHash");
                if (i >= 0 || Text("runKey") != folder) return false;
                runs.Add(new CfdLoggedRun(runId, at, folder, Text("acceptedId"), Text("surfaceHash"), Text("distro"), Optional("designName")));
                return true;
            }
            if (i < 0 || runs[i].Closed) return false;
            bool said = runs[i].EndState is not null || runs[i].UnconfirmedStep is not null;
            if (kind != "closed" && said) return false;
            runs[i] = kind switch
            {
                "ended" => runs[i] with { EndState = Text("state"), EndCode = Optional("code") },
                "unconfirmed" => runs[i] with { UnconfirmedStep = Text("step") },
                "closed" => runs[i] with { Closed = true },
                _ => throw new JsonException(kind)
            };
            return true;
        }
        catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException or FormatException or ContractError) { return false; }
    }
}

/// <summary>
/// The ownership of one case folder's log, held until disposed: by a run from before its start line to its last line, and by an act on the
/// folder (a trim, a close, a deletion). Every line is one write of the whole line, then a flush to disk.
/// </summary>
public sealed class CfdRunLogHold : IDisposable
{
    private const int Tries = 10;
    private static readonly TimeSpan Pause = TimeSpan.FromMilliseconds(100);
    private static readonly HashSet<string> RunsHere = new(StringComparer.OrdinalIgnoreCase);
    private readonly FileStream stream;
    private readonly Action<FileStream, byte[]> write;

    private CfdRunLogHold(string caseDirectory, FileStream stream, Action<FileStream, byte[]>? write)
    {
        CaseDirectory = caseDirectory;
        this.stream = stream;
        this.write = write ?? WriteAndFlush;
    }

    /// <summary>
    /// A run of this process goes on in the folder, so it is known as live: neither another program's nor interrupted. An act on the folder (a
    /// close, a deletion, a trim) holds the log too and is not one: a solver of the run that it is about can live.
    /// </summary>
    internal static bool IsRunHere(string caseDirectory)
    {
        lock (RunsHere) return RunsHere.Contains(Path.GetFullPath(caseDirectory));
    }

    public string CaseDirectory { get; }

    /// <summary>The whole line at the end of the file, then to the disk. A check replaces it to make either fail.</summary>
    internal static void WriteAndFlush(FileStream stream, byte[] line)
    {
        RandomAccess.Write(stream.SafeFileHandle, line, RandomAccess.GetLength(stream.SafeFileHandle));
        stream.Flush(flushToDisk: true);
    }

    /// <summary>Takes the one lock that says who owns the log. The product runs on Windows only.</summary>
    internal static void Own(FileStream stream)
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException();
        stream.Lock(CfdRunLog.LockOffset, 1);
    }

    /// <summary>Takes a new log: the folder must have none.</summary>
    internal static CfdRunLogHold Create(string caseDirectory, Action<FileStream, byte[]>? write = null)
    {
        // Shares read only: a reader never needs more, and a second writer is refused at the open.
        var stream = new FileStream(CfdRunLog.PathOf(caseDirectory), FileMode.CreateNew, FileAccess.Write, FileShare.Read, 1);
        try
        {
            Own(stream);
            return new CfdRunLogHold(caseDirectory, stream, write);
        }
        catch { stream.Dispose(); throw; }
    }

    /// <summary>Takes the log that is there. Null when it is owned, or a foreign program keeps it from being opened, for a second.</summary>
    public static CfdRunLogHold? TryTake(string caseDirectory) => TryTake(caseDirectory, null);

    internal static CfdRunLogHold? TryTake(string caseDirectory, Action<FileStream, byte[]>? write)
    {
        for (int i = 0; i < Tries; i++)
        {
            if (i > 0) Thread.Sleep(Pause);
            FileStream? stream = null;
            try
            {
                stream = new FileStream(CfdRunLog.PathOf(caseDirectory), FileMode.Open, FileAccess.Write, FileShare.Read, 1);
                Own(stream);
                return new CfdRunLogHold(caseDirectory, stream, write);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { stream?.Dispose(); }
        }
        return null;
    }

    /// <summary>The state of the folder's runs now, with this hold left out.</summary>
    public CfdRunLogReading Judge() => CfdRunLog.Judge(CaseDirectory, Lines());

    /// <summary>The file now, through a handle of its own: this one only writes. Nobody else can write while it is held.</summary>
    private byte[] Lines()
    {
        using var reader = CfdRunLog.OpenToRead(CaseDirectory);
        return CfdRunLog.ReadAll(reader);
    }

    internal void Started(string runId, DateTimeOffset at, string runKey, string caseModelHash, string meshHash, string acceptedId, string surfaceHash, string? distro, string? designName)
    {
        Append(new { schemaVersion = CfdRunLog.SchemaVersion, @event = "started", runId, atUtc = at.UtcDateTime, runKey, caseModelHash, meshHash, acceptedId, surfaceHash, distro, designName });
        lock (RunsHere) RunsHere.Add(Path.GetFullPath(CaseDirectory));
    }

    internal void Ended(string runId, DateTimeOffset at, string state, string? code) =>
        Append(new { schemaVersion = CfdRunLog.SchemaVersion, @event = "ended", runId, atUtc = at.UtcDateTime, state, code });

    internal void Unconfirmed(string runId, DateTimeOffset at, string step) =>
        Append(new { schemaVersion = CfdRunLog.SchemaVersion, @event = "unconfirmed", runId, atUtc = at.UtcDateTime, step });

    internal void Closed(string runId, DateTimeOffset at) =>
        Append(new { schemaVersion = CfdRunLog.SchemaVersion, @event = "closed", runId, atUtc = at.UtcDateTime });

    /// <summary>Appends one line, unless the log cannot take one or the result would break the order of the run's lines.</summary>
    private void Append<T>(T line)
    {
        byte[] added = [.. JsonSerializer.SerializeToUtf8Bytes(line), (byte)'\n'];
        // Judged with the line in place: after a line that was cut off, in a damaged or a newer log, or out of order, the whole does not read.
        if (CfdRunLog.Judge(CaseDirectory, [.. Lines(), .. added]) is { State: CfdRunLogState.Damaged or CfdRunLogState.Newer } joined)
            throw new ContractError(CfdRunLog.UnusableCode, "The run log cannot take another line: " + joined.Problem + ".");
        write(stream, added);
    }

    public void Dispose()
    {
        // The name goes first: between the two a look sees a held log that is not ours, waits, and looks again.
        lock (RunsHere) RunsHere.Remove(Path.GetFullPath(CaseDirectory));
        stream.Dispose();
    }
}
