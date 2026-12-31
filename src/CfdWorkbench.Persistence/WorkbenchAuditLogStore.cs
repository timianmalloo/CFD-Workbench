using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using CfdWorkbench.Core.Studio;

namespace CfdWorkbench.Persistence;

/// <summary>Filter and tail options for querying <see cref="WorkbenchAuditLogStore"/> or embedded <c>.cfdw</c> audit entries.</summary>
public sealed record WorkbenchAuditQuery(
    string? SessionId = null,
    string? ProjectId = null,
    string? Area = null,
    string? Action = null,
    string? Outcome = null,
    string? ErrorCode = null,
    string? ContainsText = null,
    int? TailCount = null);

/// <summary>
/// Crash-safe, zero-PII, append-only JSONL audit and workflow history log (<c>workbench-audit.jsonl</c>)
/// designed for both human auditors and AI coding agents (during <c>/investigate</c>, UAT, and automated tests).
/// Resolves its path from <c>CFDW_AUDIT_LOG_PATH</c> when set, else <see cref="TestDefaultPathOverride"/> inside
/// automated test harnesses, else <c>%LOCALAPPDATA%\CFD Workbench\audit\workbench-audit.jsonl</c>.
/// </summary>
public sealed class WorkbenchAuditLogStore
{
    public const string FormatName = "cfdw-workbench-audit/1";
    public const string PathEnvironmentVariable = "CFDW_AUDIT_LOG_PATH";
    public const int MaxEntriesReturned = 2_000;

    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);
    private static readonly JsonSerializerOptions LineJsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = false,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };
    private static readonly JsonSerializerOptions ReportJsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        NewLine = "\n",
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    private static readonly Regex SecretPattern = new(
        @"(?i)(?:bearer\s+[A-Za-z0-9._\-]{12,}|sk-[A-Za-z0-9_\-]{16,}|AIza[0-9A-Za-z_\-]{20,}|xai-[A-Za-z0-9_\-]{16,})",
        RegexOptions.CultureInvariant);

    private static readonly Regex WindowsUserPathPattern = new(
        @"(?i)(?:[A-Z]:[/\\]Users[/\\][^/\\""'\s]+|(?:/mnt/[a-z]/Users/|/home/)[^/\\""'\s]+)",
        RegexOptions.CultureInvariant);

    private readonly object writeGate = new();
    private readonly string? explicitPath;
    private string? securedDirectoryPath;
    private long localSequence;

    public WorkbenchAuditLogStore(string? explicitPath = null)
    {
        this.explicitPath = string.IsNullOrWhiteSpace(explicitPath) ? null : explicitPath.Trim();
    }

    /// <summary>Set by automated test runners so tests do not write to the user's live <c>%LOCALAPPDATA%</c> audit log unless <c>CFDW_AUDIT_LOG_PATH</c> is set.</summary>
    public static string? TestDefaultPathOverride { get; set; }

    public string ResolvedPath
    {
        get
        {
            if (!string.IsNullOrWhiteSpace(explicitPath))
                return Path.GetFullPath(explicitPath!);
            string? env = Environment.GetEnvironmentVariable(PathEnvironmentVariable);
            if (!string.IsNullOrWhiteSpace(env))
                return Path.GetFullPath(env.Trim());
            if (!string.IsNullOrWhiteSpace(TestDefaultPathOverride))
                return Path.GetFullPath(TestDefaultPathOverride!);
            return Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "CFD Workbench",
                "audit",
                "workbench-audit.jsonl");
        }
    }

    public long NextSequence() => Interlocked.Increment(ref localSequence);

    public static string ScrubSensitiveText(string? raw)
    {
        if (string.IsNullOrEmpty(raw)) return "";
        string scrubbed = SecretPattern.Replace(raw, "[REDACTED_SECRET]");
        scrubbed = WindowsUserPathPattern.Replace(scrubbed, "[REDACTED_HOME]");
        return scrubbed;
    }

    public static WorkbenchAuditEntry ScrubEntry(WorkbenchAuditEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        string summary = ScrubSensitiveText(StudioRecords.JoinChunks(entry.SummaryLines));
        string? prompt = entry.PromptOrCommandLines is { Count: > 0 }
            ? ScrubSensitiveText(StudioRecords.JoinChunks(entry.PromptOrCommandLines))
            : null;
        IReadOnlyList<string>? findings = entry.Findings is { Count: > 0 }
            ? entry.Findings.Select(ScrubSensitiveText).ToArray()
            : null;
        return entry with
        {
            SummaryLines = StudioRecords.ChunkText(summary),
            PromptOrCommandLines = string.IsNullOrWhiteSpace(prompt) ? null : StudioRecords.ChunkText(prompt),
            Findings = findings
        };
    }

    internal static bool IsReparseOrSymlink(string targetPath, bool isDirectory)
    {
        try
        {
            FileSystemInfo? link = isDirectory
                ? Directory.ResolveLinkTarget(targetPath, returnFinalTarget: false)
                : File.ResolveLinkTarget(targetPath, returnFinalTarget: false);
            if (link is not null)
                return true;
        }
        catch (FileNotFoundException)
        {
            return false;
        }
        catch (DirectoryNotFoundException)
        {
            return false;
        }

        if (isDirectory ? Directory.Exists(targetPath) : File.Exists(targetPath))
        {
            var attrs = File.GetAttributes(targetPath);
            if ((attrs & FileAttributes.ReparsePoint) != 0)
                return true;
        }
        return false;
    }

    internal static bool IsSharedOrRootDirectory(string dir)
    {
        string normalized = Path.TrimEndingDirectorySeparator(Path.GetFullPath(dir));
        StringComparison cmp = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        string? driveRoot = Path.GetPathRoot(normalized);
        if (!string.IsNullOrEmpty(driveRoot) &&
            string.Equals(normalized, Path.TrimEndingDirectorySeparator(driveRoot), cmp))
            return true;

        foreach (string shared in new[]
        {
            Path.GetTempPath(),
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData)
        })
        {
            if (!string.IsNullOrWhiteSpace(shared) &&
                string.Equals(normalized, Path.TrimEndingDirectorySeparator(Path.GetFullPath(shared)), cmp))
                return true;
        }
        return false;
    }

    public bool TryAppend(WorkbenchAuditEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        var clean = ScrubEntry(entry);
        string path = ResolvedPath;
        try
        {
            string? dir = Path.GetDirectoryName(path);
            if (string.IsNullOrEmpty(dir) || IsSharedOrRootDirectory(dir))
                return false;

            if (IsReparseOrSymlink(dir, isDirectory: true))
                return false;

            string line = JsonSerializer.Serialize(clean, LineJsonOptions) + "\n";
            byte[] utf8 = Utf8NoBom.GetBytes(line);

            lock (writeGate)
            {
                if (IsReparseOrSymlink(dir, isDirectory: true))
                    return false;
                if (OperatingSystem.IsWindows())
                {
                    string? parent = Path.GetDirectoryName(dir);
                    if (!string.IsNullOrEmpty(parent))
                    {
                        if (IsReparseOrSymlink(parent, isDirectory: true))
                            return false;
                        Directory.CreateDirectory(parent);
                    }
                    bool alreadySecured = string.Equals(securedDirectoryPath, dir, StringComparison.OrdinalIgnoreCase) &&
                                          Directory.Exists(dir);
                    if (alreadySecured)
                    {
                        if (!WindowsNative.OwnedByCurrentUser(dir))
                            return false;
                    }
                    else
                    {
                        // Fail closed if the directory is foreign-owned or ACL tightening is refused.
                        if (!WindowsNative.EnsurePrivateDirectory(dir))
                            return false;
                        securedDirectoryPath = dir;
                    }
                }
                else
                {
                    Directory.CreateDirectory(dir);
                    securedDirectoryPath = dir;
                }
                if (IsReparseOrSymlink(dir, isDirectory: true) || IsReparseOrSymlink(path, isDirectory: false))
                    return false;

                using var stream = new FileStream(
                    path,
                    FileMode.Append,
                    FileAccess.Write,
                    FileShare.ReadWrite | FileShare.Delete,
                    bufferSize: 4096);
                stream.Write(utf8, 0, utf8.Length);
                stream.Flush();
            }
            return true;
        }
        catch (Exception)
        {
            // Instrumentation and audit logging never crash a user workflow; failures degrade to false.
            return false;
        }
    }

    public IReadOnlyList<WorkbenchAuditEntry> Query(WorkbenchAuditQuery? query = null)
    {
        string path = ResolvedPath;
        try
        {
            string? dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir) && IsReparseOrSymlink(dir, isDirectory: true))
                return [];
            if (IsReparseOrSymlink(path, isDirectory: false) || !File.Exists(path))
                return [];

            var q = query ?? new WorkbenchAuditQuery();
            int cap = q.TailCount is > 0 ? Math.Min(q.TailCount.Value, MaxEntriesReturned) : MaxEntriesReturned;
            var ring = new Queue<WorkbenchAuditEntry>(Math.Min(cap, 256));

            using var stream = new FileStream(
                path,
                FileMode.Open,
                FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete,
                bufferSize: 4096);
            using var reader = new StreamReader(stream, Utf8NoBom);
            while (reader.ReadLine() is { } line)
            {
                if (string.IsNullOrWhiteSpace(line)) continue;
                try
                {
                    var parsed = JsonSerializer.Deserialize<WorkbenchAuditEntry>(line, LineJsonOptions);
                    if (parsed is not null)
                    {
                        var clean = ScrubEntry(parsed);
                        if (MatchesQuery(clean, q))
                        {
                            if (ring.Count >= cap)
                                ring.Dequeue();
                            ring.Enqueue(clean);
                        }
                    }
                }
                catch (JsonException)
                {
                    // Skip torn or malformed line rather than blinding diagnostic queries.
                }
            }
            return ring.ToArray();
        }
        catch (Exception)
        {
            return [];
        }
    }

    private static bool MatchesQuery(WorkbenchAuditEntry e, WorkbenchAuditQuery q)
    {
        if (!string.IsNullOrWhiteSpace(q.SessionId) &&
            !e.SessionId.Contains(q.SessionId.Trim(), StringComparison.OrdinalIgnoreCase))
            return false;
        if (!string.IsNullOrWhiteSpace(q.ProjectId) &&
            e.ProjectId?.Contains(q.ProjectId.Trim(), StringComparison.OrdinalIgnoreCase) != true)
            return false;
        if (!string.IsNullOrWhiteSpace(q.Area) &&
            !string.Equals(e.Area, q.Area.Trim(), StringComparison.OrdinalIgnoreCase))
            return false;
        if (!string.IsNullOrWhiteSpace(q.Action) &&
            !e.Action.Contains(q.Action.Trim(), StringComparison.OrdinalIgnoreCase))
            return false;
        if (!string.IsNullOrWhiteSpace(q.Outcome) &&
            !string.Equals(q.Outcome.Trim(), "all", StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(e.Outcome, q.Outcome.Trim(), StringComparison.OrdinalIgnoreCase))
            return false;
        if (!string.IsNullOrWhiteSpace(q.ErrorCode) &&
            !string.Equals(e.ErrorCode, q.ErrorCode.Trim(), StringComparison.OrdinalIgnoreCase))
            return false;
        if (!string.IsNullOrWhiteSpace(q.ContainsText))
        {
            string needle = q.ContainsText.Trim();
            bool match =
                StudioRecords.JoinChunks(e.SummaryLines).Contains(needle, StringComparison.OrdinalIgnoreCase) ||
                StudioRecords.JoinChunks(e.PromptOrCommandLines).Contains(needle, StringComparison.OrdinalIgnoreCase) ||
                e.Action.Contains(needle, StringComparison.OrdinalIgnoreCase) ||
                (e.Findings?.Any(f => f.Contains(needle, StringComparison.OrdinalIgnoreCase)) == true);
            if (!match) return false;
        }
        return true;
    }

    public static IReadOnlyList<WorkbenchAuditEntry> FilterEntries(
        IEnumerable<WorkbenchAuditEntry> source,
        WorkbenchAuditQuery? query = null)
    {
        ArgumentNullException.ThrowIfNull(source);
        var q = query ?? new WorkbenchAuditQuery();
        int cap = q.TailCount is > 0 ? Math.Min(q.TailCount.Value, MaxEntriesReturned) : MaxEntriesReturned;
        var list = source.Where(e => MatchesQuery(e, q)).ToList();
        if (list.Count > cap)
            list = list.Skip(list.Count - cap).ToList();
        return list;
    }

    public static string FormatHumanReport(IReadOnlyList<WorkbenchAuditEntry> entries, string? sourceLabel = null)
    {
        ArgumentNullException.ThrowIfNull(entries);
        var sb = new StringBuilder();
        if (!string.IsNullOrWhiteSpace(sourceLabel))
            sb.AppendLine($"Audit source: {sourceLabel} ({entries.Count} entry/entries)");
        else
            sb.AppendLine($"Audit history ({entries.Count} entry/entries)");

        if (entries.Count == 0)
        {
            sb.AppendLine("No matching audit entries recorded yet.");
            return sb.ToString().TrimEnd();
        }

        foreach (var e in entries)
        {
            string rev = !string.IsNullOrWhiteSpace(e.RevisionLabel) ? $" · {e.RevisionLabel}" : "";
            string code = !string.IsNullOrWhiteSpace(e.ErrorCode) ? $" [{e.ErrorCode}]" : "";
            string dur = e.DurationMs is { } ms ? $" ({ms.ToString("0.#", CultureInfo.InvariantCulture)} ms)" : "";
            string summary = StudioRecords.JoinChunks(e.SummaryLines).Replace('\n', ' ').Trim();
            sb.AppendLine($"- {e.TimestampUtc:yyyy-MM-dd HH:mm:ss}Z · #{e.Sequence} · {e.Area}/{e.Action} -> {e.Outcome}{code}{rev}{dur}");
            sb.AppendLine($"  {summary}");
            if (e.PromptOrCommandLines is { Count: > 0 })
            {
                string prompt = StudioRecords.JoinChunks(e.PromptOrCommandLines).Replace('\n', ' ').Trim();
                if (prompt.Length > 180) prompt = prompt[..180] + "…";
                sb.AppendLine($"  Prompt: {prompt}");
            }
            if (e.Findings is { Count: > 0 })
                sb.AppendLine($"  Findings: {string.Join("; ", e.Findings.Take(4))}");
        }
        return sb.ToString().TrimEnd();
    }

    public static string SerializeJsonReport(IReadOnlyList<WorkbenchAuditEntry> entries, string? sourcePath = null)
    {
        ArgumentNullException.ThrowIfNull(entries);
        var payload = new
        {
            format = FormatName,
            sourcePath = string.IsNullOrWhiteSpace(sourcePath) ? null : ScrubSensitiveText(sourcePath),
            count = entries.Count,
            entries = entries.Select(e => new
            {
                e.EventId,
                e.TimestampUtc,
                e.Sequence,
                e.SessionId,
                e.ProjectId,
                e.RevisionLabel,
                e.AcceptedId,
                e.SurfaceHash,
                e.Area,
                e.Action,
                e.Outcome,
                e.ErrorCode,
                e.DurationMs,
                promptOrCommand = e.PromptOrCommandLines is { Count: > 0 } ? StudioRecords.JoinChunks(e.PromptOrCommandLines) : null,
                summary = StudioRecords.JoinChunks(e.SummaryLines),
                e.Findings,
                e.Metrics
            }).ToArray()
        };
        return JsonSerializer.Serialize(payload, ReportJsonOptions);
    }
}
