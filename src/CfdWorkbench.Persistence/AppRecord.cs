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
/// The local app record (FR-006, Ruling 441 D7): one JSONL file on this computer, at most two of <see cref="MaxBytes"/>. Nothing is
/// sent. A caller only builds a line and puts it in a bounded queue; one background task writes. No failure here reaches the caller.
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
    private static readonly JsonSerializerOptions LineOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    private readonly string folder, path, previous;
    private readonly long maxBytes;
    private readonly Func<string?>? lastEvent;
    private readonly int uiThread = Environment.CurrentManagedThreadId;
    private readonly string session = Guid.NewGuid().ToString("N");
    // Wait mode, so that TryWrite says false when the queue is full and the line can be counted.
    private readonly Channel<AppRecordLine> queue = Channel.CreateBounded<AppRecordLine>(new BoundedChannelOptions(Capacity) { FullMode = BoundedChannelFullMode.Wait });
    private readonly CancellationTokenSource stop = new();
    private readonly object writeGate = new();
    private long seq, written, dropped, failed, unobserved;
    private bool earlierSessionsRead;
    private volatile bool ended;
    private Exception? crashed;

    /// <summary>Starts a record in <paramref name="folder"/>. Every file act, the first one included, is on the background task.</summary>
    public AppRecord(string folder, string appVersion, Func<string?>? lastEvent = null, long maxBytes = MaxBytes)
    {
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
    public void Write(AppRecordLine line)
    {
        if (ended) return;
        if (!queue.Writer.TryWrite(Stamp(line))) Interlocked.Increment(ref dropped);
    }

    /// <summary>Records a crash and waits, at most half a second, until it is on the disk. One exception gives one line.</summary>
    public void Crash(object? exceptionObject)
    {
        try
        {
            var exception = exceptionObject as Exception;
            if (exception is not null && ReferenceEquals(Interlocked.Exchange(ref crashed, exception), exception)) return;
            var line = Stamp(Describe("app.crash", exception) with
            {
                Thread = Environment.CurrentManagedThreadId == uiThread ? "ui" : System.Threading.Thread.CurrentThread.IsThreadPoolThread ? "pool" : "other",
                LastEvent = lastEvent?.Invoke()
            });
            WriteWithin(EndLimit, line, toDisk: true);
        }
        catch (Exception)
        {
            // The app is ending on its own error; the record must not replace it.
        }
    }

    /// <summary>Records a task whose exception nobody read. It is raised after a garbage collection, so the time is late.</summary>
    public void Unobserved(AggregateException exception)
    {
        if (Interlocked.Increment(ref unobserved) <= MaxUnobserved) Write(Describe("task.unobserved", exception));
    }

    /// <summary>Writes what is queued now, on the calling thread.</summary>
    internal void Flush() => WriteBatch(null, toDisk: false);

    /// <summary>Ends the session with its counts. After a crash there is no end line: the crash line is the end.</summary>
    public void Dispose()
    {
        if (ended) return;
        AppRecordLine? end = Volatile.Read(ref crashed) is null ? Stamp(new AppRecordLine { Event = "session.end" }) : null;
        ended = true;
        stop.Cancel();
        WriteWithin(EndLimit, end, toDisk: false);
    }

    private AppRecordLine Stamp(AppRecordLine line) =>
        line with { AtUtc = DateTimeOffset.UtcNow, Session = session, Seq = Interlocked.Increment(ref seq) };

    private static DateTimeOffset? ProcessStart()
    {
        using var process = Process.GetCurrentProcess();
        try { return process.StartTime.ToUniversalTime(); }
        catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) { return null; }
    }

    private static AppRecordLine Describe(string name, Exception? exception)
    {
        if (exception is null) return new AppRecordLine { Event = name };
        var outer = exception is AggregateException { InnerExceptions.Count: > 0 } many ? many.InnerExceptions[0] : exception;
        var cause = outer;
        while (cause.InnerException is { } inner) cause = inner;
        var frames = Frames(cause);
        return new AppRecordLine
        {
            Event = name,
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
            string owner = method?.DeclaringType is { } type ? TypeName(type) + "." : "";
            return $"{owner}{method?.Name ?? "unknown"}+IL_{frame.GetILOffset():x4}";
        }).ToArray();

    /// <summary>The name without type arguments, which would carry assembly names.</summary>
    private static string TypeName(Type type) => (type.IsGenericType ? type.GetGenericTypeDefinition() : type).FullName ?? type.Name;

    private async Task WriteLoopAsync()
    {
        try
        {
            while (await queue.Reader.WaitToReadAsync(stop.Token).ConfigureAwait(false))
            {
                WriteBatch(null, toDisk: false);
                await Task.Delay(BatchInterval, stop.Token).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException)
        {
            // Dispose writes the rest.
        }
    }

    /// <summary>Writes on a thread of its own, so that a disk that hangs cannot hold the app's end.</summary>
    private void WriteWithin(TimeSpan limit, AppRecordLine? last, bool toDisk)
    {
        var writer = new Thread(() => WriteBatch(last, toDisk)) { IsBackground = true, Name = "app-record-end" };
        writer.Start();
        writer.Join(limit);
    }

    private void WriteBatch(AppRecordLine? last, bool toDisk)
    {
        lock (writeGate)
        {
            var lines = new List<AppRecordLine>();
            while (queue.Reader.TryRead(out var line)) lines.Add(line);
            if (last is { Event: "session.end" })
                last = last with
                {
                    Written = written + lines.Count,
                    Dropped = Interlocked.Read(ref dropped),
                    Failed = failed,
                    Suppressed = Math.Max(0, Interlocked.Read(ref unobserved) - MaxUnobserved)
                };
            if (last is not null) lines.Add(last);
            if (lines.Count == 0) return;
            try
            {
                if (File.Exists(Path.Combine(folder, OffFileName))) { ended = true; return; }
                if (!PrepareFolder()) { failed += lines.Count; return; }
                Append(lines, toDisk);
                written += lines.Count;
            }
            catch (Exception)
            {
                // The record never disturbs the app; the count in session.end says that lines are missing.
                failed += lines.Count;
            }
        }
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

    private void Append(List<AppRecordLine> lines, bool toDisk)
    {
        var file = OpenForWriting();
        try
        {
            if (!earlierSessionsRead)
            {
                earlierSessionsRead = true;
                lines.InsertRange(0, LostSessions(file));
            }
            byte[] bytes = Encoding.UTF8.GetBytes(string.Concat(lines.Select(line => WorkbenchAuditLogStore.ScrubSensitiveText(JsonSerializer.Serialize(Clean(line), LineOptions)) + "\n")));
            if (file.Length > 0 && file.Length + bytes.Length > maxBytes)
            {
                // The handle stays open over the rename, so another process cannot write to the file in between.
                bool renamed = true;
                try { File.Move(path, previous, overwrite: true); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { renamed = false; }
                if (renamed) { file.Dispose(); file = OpenForWriting(); }
                else if (file.Length + bytes.Length > 2 * maxBytes) throw new IOException("The app record is full and could not be renamed.");
            }
            // A process that was killed in a write can leave a line without its end.
            if (file.Length > 0)
            {
                file.Seek(-1, SeekOrigin.End);
                if (file.ReadByte() != '\n') file.WriteByte((byte)'\n');
            }
            file.Seek(0, SeekOrigin.End);
            file.Write(bytes);
            file.Flush(flushToDisk: toDisk);
        }
        finally { file.Dispose(); }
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
        if (start.ProcessId is not { } id || start.ProcessStartUtc is not { } began) return false;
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
        Code = CodeOnly(line.Code),
        Thread = CodeOnly(line.Thread),
        LastEvent = CodeOnly(line.LastEvent),
        LostSession = CodeOnly(line.LostSession),
        Frames = line.Frames?.Select(frame => CodeOnly(frame)!).ToArray()
    };

    private static string? CodeOnly(string? text) => text is null || CodeText.IsMatch(text) ? text : NotACode;
}
