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
/// Every text value is a code: <see cref="AppRecord"/> writes <c>not-a-code</c> for one that is not, so no message, path, name,
/// brief or key has a field to land in. A value that was not measured is null and is left out.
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

    /// <summary>The session a <c>session.lost</c> line is about, and the time of its last line.</summary>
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
public sealed class AppRecord : IDisposable
{
    public const string FileName = "app-record.jsonl";
    public const string PreviousFileName = "app-record.1.jsonl";
    /// <summary>A file with this name in the folder turns the record off.</summary>
    public const string OffFileName = "off";
    public const string FolderVariable = "CFDW_APP_RECORD_DIR";
    public const string NotACode = "not-a-code";
    public const long MaxBytes = 1_048_576;

    private const int Capacity = 512, MaxFrames = 20, MaxUnobserved = 10, SharingViolation = unchecked((int)0x80070020);
    private static readonly TimeSpan BatchInterval = TimeSpan.FromSeconds(1), EndLimit = TimeSpan.FromMilliseconds(500), OpenLimit = TimeSpan.FromSeconds(2);
    private static readonly Regex CodeText = new(@"\A[A-Za-z0-9<][A-Za-z0-9_.:+\-`<>|$,\[\]]{0,255}\z", RegexOptions.CultureInvariant);
    /// <summary>
    /// The first parts of the product's error codes. A <see cref="ContractError"/> takes any string as its code, so a code is kept only when
    /// it has the closed shape and begins with one of these. A check compares the list with the codes in src/.
    /// </summary>
    internal static readonly HashSet<string> CodeFamilies = new(StringComparer.Ordinal)
    {
        "AI", "ANA", "ASSISTANT", "CAND", "CAT", "CFD", "DOC", "DSL", "EXPORT", "GEOMETRY", "LAB", "LIB", "NB", "OPT", "RES", "ROUTE",
        "SETUP", "SOLVER", "STATION", "STIFFNESS", "STU", "WING"
    };
    private static readonly Regex ContractCodeText = new(@"\A(?=.{1,48}\z)[A-Z0-9]+(?:-[A-Z0-9]+)+\z", RegexOptions.CultureInvariant);
    /// <summary>The shell event names a crash line may repeat; any other one is written as <see cref="NotACode"/>.</summary>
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

    /// <summary>A queued line; the background task reads the exception, so its caller never builds a stack trace.</summary>
    private readonly record struct Entry(AppRecordLine Line, Exception? Error = null);

    /// <summary>Starts a record in <paramref name="folder"/>. Every file act, the first one included, is on the background task.</summary>
    /// <param name="boundary">Called by name before each act that can fail, so that a check can make it fail there.</param>
    public AppRecord(string folder, string appVersion, Func<string?>? lastEvent = null, long maxBytes = MaxBytes, Action<string>? boundary = null)
    {
        this.boundary = boundary;
        boundary?.Invoke("create");
        this.folder = Path.GetFullPath(folder);
        path = Path.Combine(this.folder, FileName);
        previous = Path.Combine(this.folder, PreviousFileName);
        this.maxBytes = maxBytes;
        this.lastEvent = lastEvent;
        Write(new AppRecordLine
        {
            Event = "session.start",
            AppVersion = appVersion,
            Os = Environment.OSVersion.Version.ToString(),
            Architecture = RuntimeInformation.ProcessArchitecture.ToString(),
            Runtime = Environment.Version.ToString(),
            ProcessId = Environment.ProcessId,
            ProcessStartUtc = ProcessStart()
        });
        _ = Task.Run(WriteLoopAsync);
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

    /// <summary>Queues one line. It never waits and never throws; a full queue drops the line and counts it.</summary>
    public void Write(AppRecordLine line) => Enqueue(line, null);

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

    /// <summary>Records a crash and waits, at most half a second, until it is on the disk. One exception gives one line.</summary>
    public void Crash(object? exceptionObject)
    {
        try
        {
            var exception = exceptionObject as Exception;
            if (exception is not null && ReferenceEquals(Interlocked.Exchange(ref crashed, exception), exception)) return;
            WriteWithin(EndLimit, new Entry(Stamp(new AppRecordLine
            {
                Event = "app.crash",
                Thread = Environment.CurrentManagedThreadId == uiThread ? "ui" : System.Threading.Thread.CurrentThread.IsThreadPoolThread ? "pool" : "other",
                LastEvent = LastEventName()
            }), exception), toDisk: true);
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
        try
        {
            if (Interlocked.Increment(ref unobserved) <= MaxUnobserved) Enqueue(new AppRecordLine { Event = "task.unobserved" }, exception);
        }
        catch (Exception)
        {
            // Out of memory for the line itself: a record must not end the app on the finalizer thread.
            Interlocked.Increment(ref dropped);
        }
    }

    /// <summary>Writes what is queued now, on the calling thread.</summary>
    internal void Flush() => WriteBatch(null, toDisk: false);

    /// <summary>Ends the session with its counts. After a crash there is no end line: the crash line is the end.</summary>
    public void Dispose()
    {
        if (ended) return;
        try
        {
            Entry? end = Volatile.Read(ref crashed) is null ? new Entry(Stamp(new AppRecordLine { Event = "session.end" })) : null;
            ended = true;
            stop.Cancel();
            WriteWithin(EndLimit, end, toDisk: false);
        }
        catch (Exception)
        {
            // The app closes as it would without a record; the next start then calls this session lost.
        }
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

    /// <summary>
    /// Names of compiled code only: they were fixed when the code was built, so nothing a person enters can be one. Code that is made while
    /// the app runs can carry any name, so it is written as <c>dynamic</c>.
    /// </summary>
    private static IReadOnlyList<string> Frames(Exception exception) =>
        new StackTrace(exception, fNeedFileInfo: false).GetFrames().Take(MaxFrames).Select(frame =>
        {
            MethodBase? method = frame.GetMethod();
            string name = method?.DeclaringType is not { } type || type.Assembly.IsDynamic ? "dynamic" : TypeName(type) + "." + method!.Name;
            return $"{name}+IL_{frame.GetILOffset():x4}";
        }).ToArray();

    /// <summary>The name without type arguments, which would carry assembly names.</summary>
    private static string TypeName(Type type) =>
        type.Assembly.IsDynamic ? "dynamic" : (type.IsGenericType ? type.GetGenericTypeDefinition() : type).FullName ?? type.Name;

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

    /// <summary>Reads the exception and writes on a thread of its own, so that neither can hold the app's end.</summary>
    private void WriteWithin(TimeSpan limit, Entry? last, bool toDisk)
    {
        boundary?.Invoke("thread");
        var writer = new Thread(() => WriteBatch(last, toDisk)) { IsBackground = true, Name = "app-record-end" };
        writer.Start();
        writer.Join(limit);
    }

    /// <summary>Writes the queue and <paramref name="last"/>. Nothing leaves this method: a line that was not written is counted.</summary>
    private void WriteBatch(Entry? last, bool toDisk)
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
                if (lines.Count == 0) return;
                if (SwitchedOff()) { ended = true; return; }
                boundary?.Invoke("folder");
                if (PrepareFolder()) Append(lines, toDisk, ref done);
                Interlocked.Add(ref failed, lines.Count - done);
            }
        }
        catch (Exception)
        {
            Interlocked.Add(ref failed, (lines?.Count ?? 0) - done);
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
        try
        {
            if (!earlierSessionsRead)
            {
                earlierSessionsRead = true;
                lines.InsertRange(0, LostSessions(file));
            }
            while (done < lines.Count)
            {
                using var part = new MemoryStream();
                int count = 0;
                while (done + count < lines.Count)
                {
                    byte[] line = Encoding.UTF8.GetBytes(WorkbenchAuditLogStore.ScrubSensitiveText(JsonSerializer.Serialize(Clean(lines[done + count]), LineOptions)) + "\n");
                    if (part.Length + line.Length > maxBytes) break;
                    part.Write(line);
                    count++;
                }
                if (count == 0) throw new IOException("One line is larger than the app record may be.");
                bool torn = MakeRoom(ref file, part.Length);
                boundary?.Invoke("append");
                file.Seek(0, SeekOrigin.End);
                if (torn) file.WriteByte((byte)'\n');
                file.Write(part.GetBuffer(), 0, (int)part.Length);
                file.Flush(flushToDisk: toDisk);
                done += count;
                Interlocked.Add(ref written, count);
            }
        }
        finally { file.Dispose(); }
    }

    /// <summary>
    /// Keeps one budget over both files: each is at most <see cref="maxBytes"/> after the write. A full file replaces the older one; when
    /// that is refused (another program holds the older file) this throws and nothing is written. True when the last line has no end, which
    /// a process killed in a write can leave.
    /// </summary>
    private bool MakeRoom(ref FileStream file, long size)
    {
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
            if (file.Length + size + (torn ? 1 : 0) <= maxBytes)
            {
                if (new FileInfo(previous) is { Exists: true } older && older.Length > maxBytes) File.Delete(previous);
                return torn;
            }
            // The handle stays open over the rename, so another process cannot write to the file in between. It may write to the new one
            // before this process opens it, so the room is judged again. An empty file that cannot take the part never will:
            // without this the loop renames for ever.
            if (file.Length == 0) throw new IOException("The lines do not fit in one file of the app record.");
            File.Move(path, previous, overwrite: true);
            file.Dispose();
            file = OpenForWriting();
        }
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

    /// <summary>One line for each earlier session with no end and no crash line whose process is gone.</summary>
    private List<AppRecordLine> LostSessions(FileStream current)
    {
        var open = new Dictionary<string, (AppRecordLine Start, DateTimeOffset LastSeen)>(StringComparer.Ordinal);
        if (File.Exists(previous) && !WorkbenchAuditLogStore.IsReparseOrSymlink(previous, isDirectory: false))
            using (var old = UserFile.OpenRead(previous)) Follow(old, open);
        current.Seek(0, SeekOrigin.Begin);
        Follow(current, open);
        return open.Values.Where(item => !StillRuns(item.Start)).Select(item => Stamp(new AppRecordLine
        {
            Event = "session.lost",
            LostSession = item.Start.Session,
            LastSeenUtc = item.LastSeen
        })).ToList();
    }

    private static void Follow(Stream stream, Dictionary<string, (AppRecordLine Start, DateTimeOffset LastSeen)> open)
    {
        using var reader = new StreamReader(stream, Encoding.UTF8, leaveOpen: true);
        while (reader.ReadLine() is { } text)
        {
            AppRecordLine? line;
            try { line = JsonSerializer.Deserialize<AppRecordLine>(text, LineOptions); }
            catch (JsonException) { continue; }
            if (line?.Session is not { } id) continue;
            if (line.Event == "session.start") open[id] = (line, line.AtUtc);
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
        Session = CodeOnly(line.Session),
        Event = CodeOnly(line.Event)!,
        AppVersion = CodeOnly(line.AppVersion),
        Os = CodeOnly(line.Os),
        Architecture = CodeOnly(line.Architecture),
        Runtime = CodeOnly(line.Runtime),
        ExceptionType = CodeOnly(line.ExceptionType),
        CauseType = CodeOnly(line.CauseType),
        HResult = CodeOnly(line.HResult),
        Code = line.Code is null || IsProductCode(line.Code) ? line.Code : NotACode,
        Thread = CodeOnly(line.Thread),
        LastEvent = line.LastEvent is null || ShellEventNames.Contains(line.LastEvent) ? line.LastEvent : NotACode,
        LostSession = CodeOnly(line.LostSession),
        Frames = line.Frames?.Select(frame => CodeOnly(frame)!).ToArray()
    };

    internal static bool IsProductCode(string code) => ContractCodeText.IsMatch(code) && CodeFamilies.Contains(code[..code.IndexOf('-')]);

    private static string? CodeOnly(string? text) => text is null || CodeText.IsMatch(text) ? text : NotACode;
}
