using System.Collections.Concurrent;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using System.Threading.Channels;
using CfdWorkbench.Core;

namespace CfdWorkbench.Persistence;

/// <summary>
/// One line of the local app record: one thing that happened in one app process (docs/design/local-app-record.md section 2).
/// Every text value is one the product knows: <see cref="AppRecord"/> writes <c>unlisted</c> for any other, so no message, path,
/// name, brief or key has a field to land in. A value that was not measured is null and is left out.
/// </summary>
public sealed record AppRecordLine
{
    [JsonPropertyName("v")] public int Version { get; init; } = 1;
    public DateTimeOffset AtUtc { get; init; }
    /// <summary>Random, new at each start of the app.</summary>
    public string? Session { get; init; }
    /// <summary>Counts up in one session; a number that is missing is a line that was dropped.</summary>
    public long Seq { get; init; }
    public required string Event { get; init; }

    public string? AppVersion { get; init; }
    public string? Os { get; init; }
    public string? Architecture { get; init; }
    public string? Runtime { get; init; }
    public int? ProcessId { get; init; }
    public DateTimeOffset? ProcessStartUtc { get; init; }

    public string? ExceptionType { get; init; }
    /// <summary>The innermost exception's type, when it is another one.</summary>
    public string? CauseType { get; init; }
    public string? HResult { get; init; }
    /// <summary>The code of a <see cref="ContractError"/>.</summary>
    public string? Code { get; init; }
    /// <summary><c>ui</c>, <c>pool</c> or <c>other</c>.</summary>
    public string? Thread { get; init; }
    /// <summary>The name of the last shell event before a crash.</summary>
    public string? LastEvent { get; init; }
    /// <summary>Method and IL offset, innermost first; no file and no line.</summary>
    public IReadOnlyList<string>? Frames { get; init; }

    /// <summary>The session a <c>session.lost</c> or <c>session.unknown</c> line is about, and the time of its last line.</summary>
    public string? LostSession { get; init; }
    public DateTimeOffset? LastSeenUtc { get; init; }

    public long? Written { get; init; }
    public long? Dropped { get; init; }
    public long? Failed { get; init; }
    /// <summary>Unobserved tasks past the first ten of a session.</summary>
    public long? Suppressed { get; init; }
}

/// <summary>
/// The local app record (FR-006, Ruling 441 D7): one JSONL file and one older one on this computer, each at most <see cref="MaxBytes"/>.
/// Nothing is sent. A caller only puts a line in a bounded queue; one background task writes. Whatever fails here, the app behaves and
/// exits as it would without a record.
/// </summary>
/// <remarks>
/// Two app processes may write the same file. A writer opens it so that no other writer can (sharing read and delete only) and holds
/// that handle over the append and the rename, so no line is lost or torn between them.
/// </remarks>
public sealed partial class AppRecord : IDisposable
{
    public const string FileName = "app-record.jsonl";
    public const string PreviousFileName = "app-record.1.jsonl";
    /// <summary>A file with this name in the folder turns the record off.</summary>
    public const string OffFileName = "off";
    public const string FolderVariable = "CFDW_APP_RECORD_DIR";
    public const string Unlisted = "unlisted";
    /// <summary>One empty file for each session that runs, removed at its end: only a session that left it is called lost.</summary>
    public const string MarkerPrefix = "open-";
    public const long MaxBytes = 1_048_576;

    private const int Capacity = 512, MaxFrames = 20, MaxUnobserved = 10, SharingViolation = unchecked((int)0x80070020);
    private static readonly TimeSpan BatchInterval = TimeSpan.FromSeconds(1), EndLimit = TimeSpan.FromMilliseconds(500), OpenLimit = TimeSpan.FromSeconds(2);
    private static readonly Regex CodeText = new(@"\A[A-Za-z0-9<][A-Za-z0-9_.:+\-`<>|$,\[\]]{0,255}\z", RegexOptions.CultureInvariant);
    private static readonly Regex HttpCode = new(@"\AASSISTANT-HTTP-[0-9]{3}\z", RegexOptions.CultureInvariant);
    private static readonly Regex VersionText = new(@"\A[0-9]{1,9}(\.[0-9]{1,9}){1,3}\z", RegexOptions.CultureInvariant);
    private static readonly Regex SessionText = new(@"\A[0-9a-f]{32}\z", RegexOptions.CultureInvariant);
    /// <summary>The shell event names a crash line may repeat; any other one is written as <see cref="Unlisted"/>.</summary>
    private static readonly HashSet<string> ShellEventNames = new(StringComparer.Ordinal)
    {
        "a11y.notification", "assistant.request", "display.load", "display.save", "gesture.end", "rebuild.close", "rebuild.preview",
        "section.mode.enter", "shell.pane.render", "view.navigate.end", "view.surface"
    };
    private static readonly JsonSerializerOptions LineOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    // Made once: the finalizer thread allocates nothing for it outside the catch in Enqueue.
    private static readonly AppRecordLine UnobservedLine = new() { Event = "task.unobserved" };

    private readonly string folder, path, previous;
    private readonly long maxBytes;
    private readonly Func<string?>? lastEvent;
    private readonly Action<string>? boundary;
    private readonly int uiThread = Environment.CurrentManagedThreadId;
    private readonly string session = Guid.NewGuid().ToString("N");
    // Wait mode, so that TryWrite says false when the queue is full and the line can be counted.
    private readonly Channel<Entry> queue = Channel.CreateBounded<Entry>(new BoundedChannelOptions(Capacity) { FullMode = BoundedChannelFullMode.Wait });
    private readonly CancellationTokenSource stop = new();
    private readonly object writeGate = new();
    private long seq, written, dropped, failed, unobserved;
    private bool earlierSessionsRead;
    private volatile bool ended;
    private Exception? crashed;
    private bool disposed;
    // A thread that is started with the record and waits: at a crash nothing but a signal and a bounded wait is on the app's thread.
    private readonly ConcurrentQueue<(Action Act, ManualResetEventSlim Done)> endings = new();
    private readonly SemaphoreSlim endAsked = new(0);

    /// <summary>A queued line; the background task reads the exception, so its caller never builds a stack trace.</summary>
    private readonly record struct Entry(AppRecordLine Line, Exception? Error = null);

    /// <summary>Starts a record in <paramref name="folder"/>. Every file act, the first one included, is on the background task.</summary>
    /// <param name="boundary">Called by name before each act that can fail, so that a check can make it fail there.</param>
    public AppRecord(string folder, Func<string?>? lastEvent = null, long maxBytes = MaxBytes, Action<string>? boundary = null)
    {
        this.boundary = boundary;
        boundary?.Invoke("create");
        this.folder = Path.GetFullPath(folder);
        path = Path.Combine(this.folder, FileName);
        previous = Path.Combine(this.folder, PreviousFileName);
        this.maxBytes = maxBytes;
        this.lastEvent = lastEvent;
        Enqueue(new AppRecordLine
        {
            Event = "session.start",
            AppVersion = typeof(AppRecord).Assembly.GetName().Version!.ToString(3),
            Os = Environment.OSVersion.Version.ToString(),
            Architecture = RuntimeInformation.ProcessArchitecture.ToString(),
            Runtime = Environment.Version.ToString(),
            ProcessId = Environment.ProcessId,
            ProcessStartUtc = ProcessStart()
        }, null);
        _ = Task.Run(WriteLoopAsync);
        new Thread(EndLoop) { IsBackground = true, Name = "app-record-end" }.Start();
    }

    public string Session => session;

    /// <summary>
    /// The folder the product writes to, or null for no record: <see cref="FolderVariable"/> when set; none for a review or smoke start,
    /// so that no check writes to a person's own record; else the app's folder in the local app data.
    /// </summary>
    public static string? ProductFolder(Func<string, string?> environment)
    {
        if (environment(FolderVariable) is { Length: > 0 } named) return named;
        if (environment("CFDW_REVIEW_MODE") is not null || environment("CFDW_STARTUP_SMOKE") is not null) return null;
        string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        return string.IsNullOrEmpty(local) ? null : Path.Combine(local, "CFD Workbench", "app-record");
    }

    /// <summary>
    /// Queues one line. It never waits and never throws; a full queue drops the line and counts it. The fields that come from an
    /// exception are the record's own to fill: a caller's text for one is not kept.
    /// </summary>
    internal void Write(AppRecordLine line) => Enqueue(line with
    {
        ExceptionType = line.ExceptionType is null ? null : Unlisted,
        CauseType = line.CauseType is null ? null : Unlisted,
        Frames = line.Frames?.Select(_ => Unlisted).ToArray()
    }, null);

    private void Enqueue(AppRecordLine line, Exception? error)
    {
        if (ended) return;
        try
        {
            boundary?.Invoke("queue");
            if (queue.Writer.TryWrite(new Entry(Stamp(line), error))) return;
        }
        catch (Exception)
        {
            // Counted below, as a line that found no room.
        }
        Interlocked.Increment(ref dropped);
    }

    /// <summary>
    /// Records a crash and waits, at most half a second for all of it, until it is on the disk. One exception gives one line.
    /// </summary>
    public void Crash(object? exceptionObject)
    {
        try
        {
            var exception = exceptionObject as Exception;
            if (exception is not null && ReferenceEquals(Interlocked.Exchange(ref crashed, exception), exception)) return;
            string where = Environment.CurrentManagedThreadId == uiThread ? "ui" : Thread.CurrentThread.IsThreadPoolThread ? "pool" : "other";
            EndWithin(() =>
            {
                var line = Stamp(new AppRecordLine { Event = "app.crash", Thread = where, LastEvent = LastEventName() });
                if (WriteBatch(new Entry(line, exception), toDisk: true)) Remove(session);
            });
        }
        catch (Exception)
        {
            // The app is ending on its own error; the record must not replace it.
        }
    }

    /// <summary>A reader of the last event that fails must not cost the crash line.</summary>
    private string? LastEventName()
    {
        try
        {
            boundary?.Invoke("event");
            return lastEvent?.Invoke();
        }
        catch (Exception) { return null; }
    }

    /// <summary>
    /// Records a task whose exception nobody read. It is raised after a garbage collection, so the time is late, and on the finalizer
    /// thread, where an exception would end the app: here it is only queued.
    /// </summary>
    public void Unobserved(AggregateException exception)
    {
        if (Interlocked.Increment(ref unobserved) <= MaxUnobserved) Enqueue(UnobservedLine, exception);
    }

    /// <summary>Writes what is queued now, on the calling thread.</summary>
    internal void Flush() => WriteBatch(null, toDisk: false);

    /// <summary>
    /// Ends the session with its counts, in half a second at most. After a crash there is no end line: the crash line is the end. The
    /// session's marker goes first and needs neither room on the disk nor the file, so an end that cannot be written is not a loss.
    /// </summary>
    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        try
        {
            boundary?.Invoke("close");
            bool crash = Volatile.Read(ref crashed) is not null;
            Entry? end = crash || ended ? null : new Entry(Stamp(new AppRecordLine { Event = "session.end" }));
            ended = true;
            stop.Cancel();
            EndWithin(() =>
            {
                if (!crash) Remove(session);
                WriteBatch(end, toDisk: false);
            });
            endAsked.Release();   // nothing is queued for this turn, so the thread ends
        }
        catch (Exception)
        {
            // The app closes as it would without a record.
        }
    }

    private void Remove(string id)
    {
        try { File.Delete(Path.Combine(folder, MarkerPrefix + id)); }
        catch (Exception) { }   // a marker that stays makes the next start say lost
    }

    private AppRecordLine Stamp(AppRecordLine line) =>
        line with { AtUtc = DateTimeOffset.UtcNow, Session = session, Seq = Interlocked.Increment(ref seq) };

    private static DateTimeOffset? ProcessStart()
    {
        using var process = Process.GetCurrentProcess();
        try { return process.StartTime.ToUniversalTime(); }
        catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) { return null; }
    }

    private static AppRecordLine Describe(AppRecordLine line, Exception exception)
    {
        var outer = exception is AggregateException { InnerExceptions.Count: > 0 } many ? many.InnerExceptions[0] : exception;
        var cause = outer;
        while (cause.InnerException is { } inner) cause = inner;
        var frames = Frames(cause);
        return line with
        {
            ExceptionType = TypeName(outer.GetType()),
            CauseType = ReferenceEquals(cause, outer) ? null : TypeName(cause.GetType()),
            HResult = "0x" + cause.HResult.ToString("X8", System.Globalization.CultureInfo.InvariantCulture),
            Code = (cause as ContractError ?? outer as ContractError)?.Code,
            Frames = frames.Count > 0 ? frames : Frames(outer)
        };
    }

    private static IReadOnlyList<string> Frames(Exception exception) =>
        new StackTrace(exception, fNeedFileInfo: false).GetFrames().Take(MaxFrames).Select(frame =>
        {
            MethodBase? method = frame.GetMethod();
            string name = method?.DeclaringType is not { } type || !Known(type) ? Unlisted : TypeName(type) + "." + method!.Name;
            return $"{name}+IL_{frame.GetILOffset():x4}";
        }).ToArray();

    /// <summary>
    /// A type of the product, of .NET or of the UI toolkit: its name was fixed when that was built. The loaded assembly is judged by the
    /// file it came from, because any assembly can take any name: the product's and the toolkit's lie beside the program, .NET's where
    /// the runtime's own types lie. One that came from no file is not known.
    /// </summary>
    private static bool Known(Type type)
    {
        var assembly = type.Assembly;
        if (assembly.IsDynamic || assembly.Location.Length == 0 || assembly.GetName().Name is not { } name) return false;
        bool From(string? directory) => directory is not null && string.Equals(Path.GetFullPath(assembly.Location),
            Path.GetFullPath(Path.Combine(directory, name + ".dll")), StringComparison.OrdinalIgnoreCase);
        bool Named(string start) => name.StartsWith(start, StringComparison.Ordinal);
        return (Named("CfdWorkbench.") || Named("Avalonia")) && From(AppContext.BaseDirectory) ||
            (Named("System.") || Named("Microsoft.")) && From(Path.GetDirectoryName(typeof(object).Assembly.Location));
    }

    /// <summary>The name without type arguments, which would carry assembly names.</summary>
    private static string TypeName(Type type) =>
        Known(type) ? (type.IsGenericType ? type.GetGenericTypeDefinition() : type).FullName ?? type.Name : Unlisted;

    private async Task WriteLoopAsync()
    {
        try
        {
            boundary?.Invoke("loop");
            while (await queue.Reader.WaitToReadAsync(stop.Token).ConfigureAwait(false))
            {
                WriteBatch(null, toDisk: false);
                await Task.Delay(BatchInterval, stop.Token).ConfigureAwait(false);
            }
        }
        catch (Exception)
        {
            // The end of the session, or a loop that cannot go on: Dispose or a crash then writes what the queue holds.
        }
    }

    private void EndLoop()
    {
        while (true)
        {
            endAsked.Wait();
            if (!endings.TryDequeue(out var ending)) return;
            try
            {
                boundary?.Invoke("thread");
                ending.Act();
            }
            catch (Exception)
            {
                // The line is lost; the app's end is not held and not changed.
            }
            finally { ending.Done.Set(); }
        }
    }

    /// <summary>Runs <paramref name="act"/> on the waiting thread and waits for it, at most <see cref="EndLimit"/>.</summary>
    private void EndWithin(Action act)
    {
        var done = new ManualResetEventSlim();
        endings.Enqueue((act, done));
        endAsked.Release();
        done.Wait(EndLimit);
    }

    /// <summary>
    /// Writes the queue and <paramref name="last"/>. Nothing leaves this method: a line that was not written is counted. True when each
    /// line was written.
    /// </summary>
    private bool WriteBatch(Entry? last, bool toDisk)
    {
        List<AppRecordLine>? lines = null;
        int done = 0;
        try
        {
            lines = [];
            lock (writeGate)
            {
                while (queue.Reader.TryRead(out var entry)) lines.Add(Described(entry));
                if (last is { } final) lines.Add(final.Line.Event == "session.end" ? WithCounts(final.Line, lines.Count) : Described(final));
                if (lines.Count == 0) return false;
                if (SwitchedOff()) { ended = true; return false; }
                boundary?.Invoke("folder");
                if (PrepareFolder()) Append(lines, toDisk, ref done);
                Interlocked.Add(ref failed, lines.Count - done);
                return done == lines.Count;
            }
        }
        catch (Exception)
        {
            Interlocked.Add(ref failed, (lines?.Count ?? 0) - done);
            return false;
        }
    }

    private AppRecordLine WithCounts(AppRecordLine end, int before) => end with
    {
        Written = Interlocked.Read(ref written) + before,
        Dropped = Interlocked.Read(ref dropped),
        Failed = Interlocked.Read(ref failed),
        Suppressed = Math.Max(0, Interlocked.Read(ref unobserved) - MaxUnobserved)
    };

    /// <summary>A line whose exception cannot be read is kept without its fields.</summary>
    private AppRecordLine Described(Entry entry)
    {
        if (entry.Error is null) return entry.Line;
        try
        {
            boundary?.Invoke("describe");
            return Describe(entry.Line, entry.Error);
        }
        catch (Exception) { return entry.Line; }
    }

    /// <summary>True when the file <c>off</c> is there. When that cannot be told this throws, and nothing is written.</summary>
    private bool SwitchedOff()
    {
        try
        {
            boundary?.Invoke("switch");
            File.GetAttributes(Path.Combine(folder, OffFileName));
            return true;
        }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException) { return false; }
    }

    /// <summary>The same rules as the audit log's folder: not a shared folder, not a link, private to the current user.</summary>
    private bool PrepareFolder()
    {
        if (WorkbenchAuditLogStore.IsSharedOrRootDirectory(folder) || WorkbenchAuditLogStore.IsReparseOrSymlink(folder, isDirectory: true)) return false;
        string parent = Path.GetDirectoryName(folder)!;
        if (WorkbenchAuditLogStore.IsReparseOrSymlink(parent, isDirectory: true)) return false;
        Directory.CreateDirectory(parent);
        if (OperatingSystem.IsWindows()) { if (!WindowsNative.EnsurePrivateDirectory(folder)) return false; }
        else Directory.CreateDirectory(folder);
        return !WorkbenchAuditLogStore.IsReparseOrSymlink(path, isDirectory: false);
    }

    /// <summary>Writes the lines in parts that each fit in one file. <paramref name="done"/> counts the lines that need no more work.</summary>
    private void Append(List<AppRecordLine> lines, bool toDisk, ref int done)
    {
        boundary?.Invoke("open");
        var file = OpenForWriting();
        var judged = new List<AppRecordLine>();
        try
        {
            if (!earlierSessionsRead)
            {
                earlierSessionsRead = true;
                judged = EarlierSessions(file);
                lines.InsertRange(0, judged);
                if (!ended) File.Create(Path.Combine(folder, MarkerPrefix + session)).Dispose();
            }
            while (done < lines.Count)
            {
                using var part = new MemoryStream();
                int count = 0;
                while (done + count < lines.Count)
                {
                    byte[] line = Encoded(lines[done + count]);
                    if (part.Length + line.Length > maxBytes) break;
                    part.Write(line);
                    count++;
                }
                if (count == 0) throw new IOException("One line is larger than the app record may be.");
                var (torn, carried) = MakeRoom(ref file, part.Length);
                boundary?.Invoke("append");
                file.Seek(0, SeekOrigin.End);
                if (torn) file.WriteByte((byte)'\n');
                file.Write(carried);
                file.Write(part.GetBuffer(), 0, (int)part.Length);
                file.Flush(flushToDisk: toDisk);
                done += count;
                Interlocked.Add(ref written, count);
            }
            foreach (var line in judged)
                if (line.LostSession is { } id && SessionText.IsMatch(id)) Remove(id);
        }
        finally { file.Dispose(); }
    }

    private static byte[] Encoded(AppRecordLine line) =>
        Encoding.UTF8.GetBytes(WorkbenchAuditLogStore.ScrubSensitiveText(JsonSerializer.Serialize(Clean(line), LineOptions)) + "\n");

    /// <summary>
    /// Keeps one budget over both files: each is at most <see cref="maxBytes"/> after the write. A full file replaces the older one; when
    /// that is refused (another program holds the older file) this throws and nothing is written. Torn is true when the last line has no
    /// end, which a process killed in a write can leave. Carried is the start line of each session with no end that the older file took
    /// with it: a session that still runs must not drop out of the record.
    /// </summary>
    private (bool Torn, byte[] Carried) MakeRoom(ref FileStream file, long size)
    {
        byte[] carried = [];
        while (true)
        {
            // Only a file from elsewhere is over the limit. It is emptied, not kept as the older one.
            if (file.Length > maxBytes) file.SetLength(0);
            bool torn = false;
            if (file.Length > 0)
            {
                file.Seek(-1, SeekOrigin.End);
                torn = file.ReadByte() != '\n';
            }
            if (file.Length + carried.Length + size + (torn ? 1 : 0) <= maxBytes)
            {
                if (new FileInfo(previous) is { Exists: true } older && older.Length > maxBytes) File.Delete(previous);
                return (torn, carried);
            }
            // The handle stays open over the rename, so another process cannot write to the file in between. It may write to the new one
            // before this process opens it, so the room is judged again. An empty file that cannot take the part never will:
            // without this the loop renames for ever.
            if (file.Length == 0)
            {
                if (carried.Length == 0) throw new IOException("The lines do not fit in one file of the app record.");
                carried = [];
                continue;
            }
            carried = [.. carried, .. OpenStartsOnlyInOlder(file)];
            File.Move(path, previous, overwrite: true);
            file.Dispose();
            file = OpenForWriting();
        }
    }

    private byte[] OpenStartsOnlyInOlder(FileStream current)
    {
        var open = new Dictionary<string, (AppRecordLine Start, DateTimeOffset LastSeen)>(StringComparer.Ordinal);
        if (!FollowOlder(open)) return [];
        var here = new HashSet<string>(StringComparer.Ordinal);
        current.Seek(0, SeekOrigin.Begin);
        Follow(current, open, here);
        var carried = open.Where(item => !here.Contains(item.Key)).Select(item => item.Value.Start).ToLookup(PassesGate);
        Interlocked.Add(ref dropped, carried[false].Count());
        return carried[true].SelectMany(Encoded).ToArray();
    }

    /// <summary>
    /// A line that is read from the file is copied only when it is a start line as this record writes one: no other field, and each
    /// value one that the gate for new lines keeps.
    /// </summary>
    private static bool PassesGate(AppRecordLine read) => read == Clean(new AppRecordLine
    {
        Event = "session.start",
        AtUtc = read.AtUtc,
        Session = read.Session,
        Seq = read.Seq,
        AppVersion = read.AppVersion,
        Os = read.Os,
        Architecture = read.Architecture,
        Runtime = read.Runtime,
        ProcessId = read.ProcessId,
        ProcessStartUtc = read.ProcessStartUtc
    });

    private bool FollowOlder(Dictionary<string, (AppRecordLine Start, DateTimeOffset LastSeen)> open)
    {
        if (new FileInfo(previous) is not { Exists: true } file || file.Length > maxBytes ||
            WorkbenchAuditLogStore.IsReparseOrSymlink(previous, isDirectory: false)) return false;
        using var old = UserFile.OpenRead(previous);
        Follow(old, open);
        return true;
    }

    /// <summary>Opens the record so that no other writer can, and waits a short time for one that has it.</summary>
    private FileStream OpenForWriting()
    {
        var waited = Stopwatch.StartNew();
        while (true)
        {
            try { return new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.Read | FileShare.Delete); }
            catch (IOException e) when (e.HResult == SharingViolation && waited.Elapsed < OpenLimit) { System.Threading.Thread.Sleep(5); }
        }
    }

    /// <summary>
    /// One line for each earlier session with no end and no crash line whose process is gone: <c>session.lost</c> when its marker is
    /// still there, <c>session.unknown</c> when it is not, as after a clean end that could not be written.
    /// </summary>
    private List<AppRecordLine> EarlierSessions(FileStream current)
    {
        var open = new Dictionary<string, (AppRecordLine Start, DateTimeOffset LastSeen)>(StringComparer.Ordinal);
        FollowOlder(open);
        current.Seek(0, SeekOrigin.Begin);
        Follow(current, open);
        return open.Where(item => !StillRuns(item.Value.Start)).Select(item => Stamp(new AppRecordLine
        {
            Event = SessionText.IsMatch(item.Key) && File.Exists(Path.Combine(folder, MarkerPrefix + item.Key)) ? "session.lost" : "session.unknown",
            LostSession = item.Key,
            LastSeenUtc = item.Value.LastSeen
        })).ToList();
    }

    private static void Follow(Stream stream, Dictionary<string, (AppRecordLine Start, DateTimeOffset LastSeen)> open, HashSet<string>? started = null)
    {
        using var reader = new StreamReader(stream, Encoding.UTF8, leaveOpen: true);
        while (reader.ReadLine() is { } text)
        {
            AppRecordLine? line;
            try { line = JsonSerializer.Deserialize<AppRecordLine>(text, LineOptions); }
            catch (JsonException) { continue; }
            if (line?.Session is not { } id) continue;
            if (line.Event == "session.start")
            {
                // A start that was carried over a rotation keeps the latest time that was seen.
                open[id] = (line, open.TryGetValue(id, out var before) && before.LastSeen > line.AtUtc ? before.LastSeen : line.AtUtc);
                started?.Add(id);
            }
            else if (line.Event is "session.end" or "app.crash") open.Remove(id);
            else if (open.TryGetValue(id, out var known)) open[id] = (known.Start, line.AtUtc);
            if (line.LostSession is { } lost) open.Remove(lost);
        }
    }

    private static bool StillRuns(AppRecordLine start)
    {
        if (start.ProcessId is not { } id || start.ProcessStartUtc is not { } began) return true;   // not known: a false loss is worse than a missing one
        try
        {
            using var process = Process.GetProcessById(id);
            return Math.Abs((process.StartTime.ToUniversalTime() - began.UtcDateTime).TotalSeconds) < 2;
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException) { return false; }
        catch (System.ComponentModel.Win32Exception) { return true; }   // it runs and may not be read: it is not called lost
    }

    private static AppRecordLine Clean(AppRecordLine line) => line with
    {
        Session = SessionOnly(line.Session),
        Event = CodeOnly(line.Event)!,
        AppVersion = VersionOnly(line.AppVersion),
        Os = VersionOnly(line.Os),
        Architecture = line.Architecture is null || Enum.GetNames<Architecture>().Contains(line.Architecture) ? line.Architecture : Unlisted,
        Runtime = VersionOnly(line.Runtime),
        HResult = CodeOnly(line.HResult),
        Code = line.Code is null || IsProductCode(line.Code) ? line.Code : Unlisted,
        Thread = CodeOnly(line.Thread),
        LastEvent = line.LastEvent is null || ShellEventNames.Contains(line.LastEvent) ? line.LastEvent : Unlisted,
        LostSession = SessionOnly(line.LostSession),
    };

    internal static bool IsProductCode(string code) => ProductCodes.Contains(code) || HttpCode.IsMatch(code);

    private static string? VersionOnly(string? text) => text is null || VersionText.IsMatch(text) ? text : Unlisted;

    private static string? SessionOnly(string? text) => text is null || SessionText.IsMatch(text) ? text : Unlisted;

    private static string? CodeOnly(string? text) => text is null || CodeText.IsMatch(text) ? text : Unlisted;
}
