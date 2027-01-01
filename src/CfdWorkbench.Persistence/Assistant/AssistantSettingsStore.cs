using System.Buffers;
using System.Diagnostics.Metrics;
using CfdWorkbench.Core;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using CfdWorkbench.Core.Assistant;

namespace CfdWorkbench.Persistence.Assistant;

/// <summary>
/// Closed-DTO installation-local persistence for <c>assistant/assistant.json</c> (<c>cfdw-assistant</c> v2, max 256 KiB)
/// and delete-sharing-safe append-only <c>assistant/assistant-audit.jsonl</c> (docs/design/byok-assistants.md §3.2, C3).
/// Enforces private directory ACLs (<see cref="WindowsNative.EnsurePrivateDirectory"/> / POSIX <c>0700</c>),
/// symlink/reparse refusal, fail-closed <c>never-write</c> on <c>version &gt; 2</c>, and strict rejection of any
/// secret/API-key property on parse and write.
/// </summary>
public sealed class AssistantSettingsStore : IAssistantSettingsStore
{
    public const int MaxSettingsBytes = 262_144;
    private static readonly Meter Meter = new("CfdWorkbench.Assistant");
    private static readonly Counter<long> Loads = Meter.CreateCounter<long>("assistant.settings.load");

    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);

    private static readonly JsonDocumentOptions StrictJsonOptions = new()
    {
        MaxDepth = 8,
        CommentHandling = JsonCommentHandling.Disallow,
        AllowTrailingCommas = false
    };

    private static readonly HashSet<string> ForbiddenSecretPropertyNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "apiKey",
        "api_key",
        "api-key",
        "secret",
        "secretKey",
        "secret_key",
        "token",
        "accessToken",
        "access_token",
        "authorization",
        "password",
        "credential",
        "credentials",
        "bearer"
    };

    private static readonly HashSet<string> AllowedV2 = new(StringComparer.Ordinal)
    {
        "format", "version", "providers", "activeProvider", "councilRoster", "coordinatorProvider",
        "showContextualTooltips", "evalReceipts"
    };

    private static readonly HashSet<string> ProfileFields = new(StringComparer.Ordinal)
    {
        "providerKind", "enabled", "endpointUrl", "frontierModelId", "optionalFastModelId",
        "dailyRequestCap", "perRequestMaxTokens", "timeoutSeconds"
    };

    private static readonly HashSet<string> AllowedRootProperties = new(StringComparer.Ordinal)
    {
        "format",
        "version",
        "providerKind",
        "endpointUrl",
        "modelId",
        "optionalFastModelId",
        "perRequestMaxTokens",
        "dailyRequestCap",
        "timeoutSeconds",
        "showContextualTooltips",
        "evalReceipts"
    };

    private static readonly HashSet<string> AllowedReceiptProperties = new(StringComparer.Ordinal)
    {
        "receiptId",
        "providerKind",
        "endpointOrigin",
        "modelId",
        "evalThresholdsVersion",
        "evaluatedAtUtc",
        "allActiveItemsMetThreshold",
        "items",
        "contentHash",
        "mode",
        "caseResults"
    };

    private static readonly HashSet<string> AllowedEvalCaseProperties = new(StringComparer.Ordinal)
    {
        "caseId",
        "itemId",
        "sentToModel",
        "outcomeKind",
        "passed",
        "errorCode",
        "reason",
        "durationMs"
    };

    private static readonly HashSet<string> AllowedEvalItemProperties = new(StringComparer.Ordinal)
    {
        "itemId",
        "title",
        "passedCases",
        "totalCases",
        "passRate",
        "threshold",
        "reserved",
        "metThreshold"
    };

    private readonly Func<string, bool> ownerProbe;
    private readonly SemaphoreSlim settingsGate = new(1, 1);
    private byte[]? loadedV1;
    private readonly SemaphoreSlim auditGate = new(1, 1);
    private bool neverWrite;
    private string? neverWriteCode;
    private bool sessionOnly;

    public AssistantSettingsStore(string root)
        : this(root, WindowsOwner)
    {
    }

    internal AssistantSettingsStore(string root, Func<string, bool> ownerProbe)
    {
        if (string.IsNullOrWhiteSpace(root))
            throw new ArgumentException("Root directory is required.", nameof(root));
        Root = Path.GetFullPath(root);
        this.ownerProbe = ownerProbe ?? WindowsOwner;
    }

    public string Root { get; }
    public string AssistantDirectory => Path.Combine(Root, "assistant");
    public string SettingsPath => Path.Combine(AssistantDirectory, "assistant.json");
    public string AuditPath => Path.Combine(AssistantDirectory, "assistant-audit.jsonl");

    public async Task<AssistantSettingsLoadResult> LoadSettingsAsync(CancellationToken ct = default)
    {
        await settingsGate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            var loaded = await LoadSettingsCoreAsync(ct).ConfigureAwait(false);
            if (loaded.Outcome == "restored" || loaded.Settings.FutureVersionReadOnly)
                Loads.Add(1, new KeyValuePair<string, object?>("version", loaded.Settings.LoadedSchemaVersion));
            return loaded;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            neverWrite = true;
            neverWriteCode = "ASSISTANT-IO";
            return new AssistantSettingsLoadResult(
                AssistantSettings.CreateDefault(),
                "never-write",
                ["ASSISTANT-IO"],
                NeverWrite: true,
                SessionOnly: true);
        }
        finally
        {
            settingsGate.Release();
        }
    }

    public async Task<AssistantSettingsSaveResult> SaveSettingsAsync(AssistantSettings settings, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(settings);

        if (settings.FutureVersionReadOnly)
            return new(false, "never-write", AssistantSettings.FutureVersionCode, "Newer settings are read-only.");
        if (!TryValidateSettingsForWrite(settings, out string? valCode, out string? valMsg))
            return new AssistantSettingsSaveResult(false, "rejected", valCode, valMsg);

        await settingsGate.WaitAsync(ct).ConfigureAwait(false);
        try { return await SaveCoreAsync(settings, ct).ConfigureAwait(false); }
        finally { settingsGate.Release(); }
    }

    private async Task<FileStream> LockStoreAsync(CancellationToken ct)
    {
        string path = Path.Combine(AssistantDirectory, "assistant.lock");
        for (int i = 0; ; ++i)
        {
            ct.ThrowIfCancellationRequested();
            if (IsLinked(path)) throw new IOException("Linked assistant lock.");
            try { return new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None); }
            catch (IOException ex) when (i < 100 && (ex.HResult & 0xffff) is 32 or 33)
            {
                await Task.Delay(10, ct).ConfigureAwait(false);
            }
        }
    }

    private async Task<AssistantSettingsSaveResult> SaveCoreAsync(AssistantSettings settings, CancellationToken ct)
    {
        try
        {
            if (IsLinked(Root) || IsLinked(AssistantDirectory) || IsLinked(SettingsPath) || sessionOnly)
            {
                sessionOnly = true;
                return new AssistantSettingsSaveResult(false, "session-only", "ASSISTANT-SYMLINK-REFUSED", "Refusing symlink or untrusted settings directory.");
            }

            if (Directory.Exists(AssistantDirectory) && !SafeOwnerProbe(AssistantDirectory))
            {
                sessionOnly = true;
                return new AssistantSettingsSaveResult(false, "session-only", "ASSISTANT-OWNER-REFUSED", "Settings directory is not owned by the current user.");
            }

            if (neverWrite)
                return new AssistantSettingsSaveResult(false, "never-write", neverWriteCode ?? "ASSISTANT-VERSION", "Existing assistant.json is protected (never-write).");

            if (!EnsurePrivateDirectory(AssistantDirectory))
            {
                sessionOnly = true;
                return new AssistantSettingsSaveResult(false, "session-only", "ASSISTANT-OWNER-REFUSED", "Could not enforce private directory permissions.");
            }

            using var storeLock = await LockStoreAsync(ct).ConfigureAwait(false);
            byte[]? original = File.Exists(SettingsPath)
                ? await ReadBoundedUserFileAsync(SettingsPath, MaxSettingsBytes, ct).ConfigureAwait(false) : null;
            if (loadedV1 != null && (original == null || !loadedV1.SequenceEqual(original)))
                return new(false, "never-write", "ASSISTANT-SETTINGS-CHANGED", "Settings changed during migration.");
            if (original != null)
            {
                var existing = ParseSettingsBytes(original);
                if (existing.NeverWrite)
                {
                    neverWrite = true;
                    neverWriteCode = existing.Codes.Count > 0 ? existing.Codes[0] : "ASSISTANT-VERSION";
                    return new AssistantSettingsSaveResult(false, "never-write", neverWriteCode, "Existing assistant.json is protected (never-write).");
                }
                if (existing.Settings.LoadedSchemaVersion == 1)
                    await BackupOriginalAsync(original, ct).ConfigureAwait(false);
            }

            byte[] serialized = SerializeSettings(settings);
            if (serialized.Length > MaxSettingsBytes)
                return new AssistantSettingsSaveResult(false, "rejected", "ASSISTANT-SIZE", "Serialized assistant settings exceed the 256 KiB cap.");

            // Defense in depth: verify serialized bytes contain zero forbidden secret keys before writing to disk.
            if (!VerifySerializedNoSecrets(serialized))
                return new AssistantSettingsSaveResult(false, "rejected", "ASSISTANT-SECRET-FORBIDDEN", "Secret fields are forbidden in assistant.json.");

            string tempPath = Path.Combine(AssistantDirectory, $"assistant.json.{Guid.NewGuid():N}.tmp");
            try
            {
                await using (var fs = new FileStream(tempPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, FileOptions.Asynchronous | FileOptions.WriteThrough))
                {
                    await fs.WriteAsync(serialized, ct).ConfigureAwait(false);
                    await fs.FlushAsync(ct).ConfigureAwait(false);
                    fs.Flush(flushToDisk: true);
                }

                if (IsLinked(SettingsPath))
                {
                    sessionOnly = true;
                    return new AssistantSettingsSaveResult(false, "session-only", "ASSISTANT-SYMLINK-REFUSED", "Refusing symlinked assistant.json.");
                }

                if (original != null)
                {
                    var current = await ReadBoundedUserFileAsync(SettingsPath, MaxSettingsBytes, ct).ConfigureAwait(false);
                    if (!original.SequenceEqual(current))
                    {
                        TryDeleteQuietly(tempPath);
                        return new(false, "never-write", ParseSettingsBytes(current).Settings.FutureVersionReadOnly
                            ? AssistantSettings.FutureVersionCode : "ASSISTANT-SETTINGS-CHANGED", "Settings changed during save.");
                    }
                }
                File.Move(tempPath, SettingsPath, overwrite: original != null);
                loadedV1 = null;
                return new AssistantSettingsSaveResult(true, "saved", null, null);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                TryDeleteQuietly(tempPath);
                return new AssistantSettingsSaveResult(false, "failed", "ASSISTANT-IO", "Failed to save assistant.json.");
            }
            catch
            {
                TryDeleteQuietly(tempPath);
                throw;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or OversizeFileException)
        {
            return new(false, "failed", "ASSISTANT-IO", "Cannot lock, verify or back up assistant settings.");
        }
    }

    private async Task BackupOriginalAsync(byte[] original, CancellationToken ct)
    {
        string path = Path.Combine(AssistantDirectory, "assistant.v1.bak");
        if (IsLinked(path)) throw new IOException("Linked backup refused.");
        if (!File.Exists(path))
        {
            using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            file.Write(original);
            file.Flush(flushToDisk: true);
        }
        var backup = await ReadBoundedUserFileAsync(path, MaxSettingsBytes, ct).ConfigureAwait(false);
        if (IsLinked(path) || !original.SequenceEqual(backup))
            throw new IOException("Backup differs from original settings.");
    }

    public Task<bool> AppendAuditEntryAsync(AssistantAuditEntry entry, CancellationToken ct = default) =>
        WriteAuditAsync(entry, null, ct);

    public Task<bool> ReserveRequestCreditAsync(AssistantAuditEntry attempt, int cap, CancellationToken ct = default) =>
        WriteAuditAsync(attempt with { ConsentAction = "consented", Verdict = "reserved" }, cap, ct);

    /// <summary>
    /// One file for each running council, open as long as the run lives. Windows deletes it when the run ends or its process dies, so
    /// a file that can be opened alone belongs to nobody. All of it happens under the lock of the store: two runs that start at
    /// once cannot both count on the same money.
    /// </summary>
    public async Task<CouncilAllowance> TakeAllowanceAsync(string run, decimal? stop, decimal? total, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(run);
        string folder = Path.Combine(AssistantDirectory, "council-live");
        if (IsLinked(Root) || IsLinked(AssistantDirectory) || IsLinked(folder) || !EnsurePrivateDirectory(AssistantDirectory) || !EnsurePrivateDirectory(folder))
            throw NotReserved();
        try { return await TakeUnderLockAsync(folder, run, stop, total, ct).ConfigureAwait(false); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { throw NotReserved(); }
    }

    private static ContractError NotReserved() => new("ASSISTANT-IO", "The amount of this council could not be reserved. Nothing was sent.");

    private async Task<CouncilAllowance> TakeUnderLockAsync(string folder, string run, decimal? stop, decimal? total, CancellationToken ct)
    {
        using var storeLock = await LockStoreAsync(ct).ConfigureAwait(false);
        // Read here, under the lock, and not taken from the preview: it may have changed, or be readable no longer.
        try { MendTornLine(); }
        // The reading that follows says so, and only a start under a total needs it.
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        var record = await ReadRowsAsync(ct).ConfigureAwait(false);
        decimal held = 0;
        bool unlimited = false;
        decimal? shared = total;
        foreach (string file in Directory.EnumerateFiles(folder, "*.run"))
        {
            if (IsLinked(file) || IsAbandoned(file)) continue;
            // The total that a running council was promised holds for this one as well.
            var (amount, itsTotal) = await ReadAllowanceAsync(file, ct).ConfigureAwait(false);
            shared = CouncilLedger.Lesser(shared, itsTotal);
            if (amount is not { } other)
            {
                unlimited = true;
                continue;
            }
            // What that run has used stands in the rows already. The rest of its amount is still its own.
            string id = Path.GetFileNameWithoutExtension(file);
            held += Math.Max(0, other - CouncilLedger.Of(record.Rows.Where(r => r.CouncilRun == id)).Total);
        }
        if (shared is { } set)
        {
            if (unlimited)
                throw new ContractError("WING-COUNCIL-RUNNING", "Another council runs without an amount, so a total for all runs cannot be kept. Wait until it ends, or stop it.");
            if (stop == null && total == null)
                throw new ContractError("WING-COUNCIL-AMOUNT-NEEDED", $"A total of {CouncilModelTable.Dollars(set)} is set for all councils while another one runs, so this one needs an amount.");
            record.OrRefuse();
        }
        decimal? mine = CouncilLedger.Lesser(stop, shared - CouncilLedger.Of(record.Rows).Total - held);
        if (mine <= 0) return new(mine);
        var live = new FileStream(Path.Combine(folder, run + ".run"), FileMode.CreateNew, FileAccess.ReadWrite, FileShare.Read, 1, FileOptions.DeleteOnClose | FileOptions.WriteThrough);
        live.Write(Encoding.UTF8.GetBytes(string.Create(CultureInfo.InvariantCulture, $"{mine};{shared}")));
        live.Flush(flushToDisk: true);
        return new(mine, live);
    }

    private static bool IsAbandoned(string file)
    {
        try
        {
            using var alone = new FileStream(file, FileMode.Open, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose);
            return true;
        }
        catch (FileNotFoundException) { return true; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }

    // A null amount: that run has no limit. A file that stays unreadable ends this start, because its total may hold for this run too.
    private static async Task<(decimal? Amount, decimal? Total)> ReadAllowanceAsync(string file, CancellationToken ct)
    {
        for (int i = 0; ; i++)
        try
        {
            using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(stream);
            string[] parts = reader.ReadToEnd().Split(';');
            // Only an empty place says "no limit". An amount that cannot be read is not known, and this start ends.
            decimal? Dollars(int i) => i >= parts.Length ? throw new IOException("An amount is missing.") : parts[i].Length == 0 ? null :
                decimal.TryParse(parts[i], NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out decimal dollars) ? dollars : throw new IOException("An amount is not a number.");
            return (Dollars(0), Dollars(1));
        }
        catch (FileNotFoundException) { return (0, null); }
        // Windows refuses a file for a moment while the run that owns it ends.
        catch (Exception e) when (i < 20 && e is IOException or UnauthorizedAccessException) { await Task.Delay(10, ct).ConfigureAwait(false); }
    }

    private async Task<bool> WriteAuditAsync(AssistantAuditEntry entry, int? cap, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(entry);
        if (!Enum.IsDefined(entry.ProviderKind)) throw new ContractError(AssistantSettings.UnknownProviderCode);
        await auditGate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (IsLinked(Root) || IsLinked(AssistantDirectory) || IsLinked(AuditPath))
                return false;

            if (Directory.Exists(AssistantDirectory) && !SafeOwnerProbe(AssistantDirectory))
                return false;

            if (!EnsurePrivateDirectory(AssistantDirectory))
                return false;

            using var storeLock = await LockStoreAsync(ct).ConfigureAwait(false);
            if (IsLinked(AuditPath) || Directory.Exists(AuditPath)) return false;
            // A new row behind half a line would be lost with it.
            MendTornLine();
            if (cap is int limit)
            {
                if (IsLinked(SettingsPath) || Directory.Exists(SettingsPath)) return false;
                if (File.Exists(SettingsPath))
                {
                    var (loaded, _) = await InspectExistingSettingsFileAsync(ct).ConfigureAwait(false);
                    var profile = loaded.Settings.Providers.SingleOrDefault(p => p.ProviderKind == entry.ProviderKind);
                    if (loaded.NeverWrite || profile is not { Enabled: true } ||
                        AssistantEvalSuite.CanonicalizeEndpointOrigin(profile.EndpointUrl) != entry.EndpointOrigin ||
                        (entry.ModelId != profile.FrontierModelId && entry.ModelId != profile.OptionalFastModelId)) return false;
                    limit = Math.Min(limit, profile.DailyRequestCap);
                }
                var day = DateOnly.FromDateTime(entry.TimestampUtc.UtcDateTime);
                int used = await CountCreditsAsync(entry.ProviderKind, day, entry.RequestId, ct).ConfigureAwait(false);
                if (used >= limit) return false;
            }
            ct.ThrowIfCancellationRequested();

            byte[] lineBytes = SerializeAuditLine(entry);
            await using var fs = new FileStream(
                AuditPath,
                FileMode.Append,
                FileAccess.Write,
                FileShare.ReadWrite | FileShare.Delete,
                4096,
                FileOptions.Asynchronous | FileOptions.WriteThrough);
            await fs.WriteAsync(lineBytes, ct).ConfigureAwait(false);
            await fs.FlushAsync(ct).ConfigureAwait(false);
            fs.Flush(flushToDisk: true);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
        finally
        {
            auditGate.Release();
        }
    }

    public async Task<IReadOnlyList<AssistantAuditEntry>> ReadAuditEntriesAsync(int maxEntries = 200, CancellationToken ct = default)
    {
        if (maxEntries <= 0)
            return [];

        var all = (await ReadRowsAsync(ct).ConfigureAwait(false)).Rows;
        return all.Count <= maxEntries ? all : [.. all.Skip(all.Count - maxEntries)];
    }

    public async Task<AssistantLedgerRows> ReadLedgerRowsAsync(CancellationToken ct = default)
    {
        await MendUnderLockAsync(ct).ConfigureAwait(false);
        var read = await ReadRowsAsync(ct).ConfigureAwait(false);
        return read.Problem != null ? read : read with { SetAside = TakeTornNotice() };
    }

    private string TornPath => Path.Combine(AssistantDirectory, "assistant-audit-torn.txt");

    /// <summary>A half-written line is mended by who holds the lock of the store: without it, the line may be one that is being written now.</summary>
    private async Task MendUnderLockAsync(CancellationToken ct)
    {
        try
        {
            if (UnsafeForRead(Root) || UnsafeForRead(AssistantDirectory) || IsLinked(AuditPath) || !EndsInHalfALine()) return;
            using var storeLock = await LockStoreAsync(ct).ConfigureAwait(false);
            MendTornLine();
        }
        // The reading that follows finds the line still there and refuses.
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    private bool EndsInHalfALine()
    {
        if (!File.Exists(AuditPath)) return false;
        using var file = OpenAuditRead(AuditPath);
        if (file.Length == 0) return false;
        file.Seek(-1, SeekOrigin.End);
        return file.ReadByte() != '\n';
    }

    /// <summary>
    /// Every row ends with a line end, so a last line without one was cut by a crash while it was written. It goes into a file of its
    /// own. A request whose first row stands above it keeps its reservation in full, because its outcome is not known. A first row
    /// that was cut still counts when its amount can be read. If it cannot, its request never left: it goes out only after that row is
    /// on the disk. Call it under the lock of the store.
    /// </summary>
    private void MendTornLine()
    {
        if (IsLinked(AuditPath) || IsLinked(TornPath) || !EndsInHalfALine()) return;
        using var file = new FileStream(AuditPath, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite | FileShare.Delete, 4096, FileOptions.WriteThrough);
        byte[] bytes = new byte[file.Length];
        file.ReadExactly(bytes);
        int start = bytes.AsSpan().LastIndexOf((byte)'\n') + 1;
        byte[] half = bytes[start..];
        string line = Encoding.UTF8.GetString(half);
        byte[] row = [];
        // Only the line end is missing.
        if (TryParseAuditLine(line, out _, out _)) row = [.. half, (byte)'\n'];
        else
        {
            using (var torn = new FileStream(TornPath, FileMode.Append, FileAccess.Write, FileShare.Read, 4096, FileOptions.WriteThrough))
            {
                torn.Write([.. half, (byte)'\n']);
                torn.Flush(flushToDisk: true);
            }
            // The whole fields of the line end at a comma. An amount behind the last one may have lost digits.
            for (int comma = line.LastIndexOf(','); comma > 0; comma = line.LastIndexOf(',', comma - 1))
            {
                if (!TryParseAuditLine(line[..comma] + "}", out var found, out _)) continue;
                if (found is { ConsentAction: "consented", ReservedDollars: not null } && !Encoding.UTF8.GetString(bytes, 0, start).Contains(
                    $"\"requestId\":\"{found.RequestId}\"", StringComparison.Ordinal))
                    row = SerializeAuditLine(found with { Verdict = "reserved", SettledDollars = null, SettledIsAtMost = false });
                break;
            }
        }
        file.SetLength(start);
        file.Seek(start, SeekOrigin.Begin);
        file.Write(row);
        file.Flush(flushToDisk: true);
    }

    /// <summary>The file of a half-written line, once: then it gets the name under which it stays.</summary>
    private string? TakeTornNotice()
    {
        try
        {
            if (IsLinked(TornPath) || !File.Exists(TornPath)) return null;
            string kept = Path.Combine(AssistantDirectory, string.Create(CultureInfo.InvariantCulture, $"assistant-audit-torn-{DateTime.UtcNow:yyyyMMdd-HHmmss-fff}.txt"));
            File.Move(TornPath, kept);
            return kept;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>The rows that could be read, and what is wrong with the rest: a file that refuses and a damaged line are not "no rows".</summary>
    private async Task<AssistantLedgerRows> ReadRowsAsync(CancellationToken ct)
    {
        if (UnsafeForRead(Root) || UnsafeForRead(AssistantDirectory) || IsLinked(AuditPath))
            return new([], CouncilLedger.Unread(AuditPath));

        int number = 0;
        int? damaged = null;
        var unknown = new List<(AssistantAuditEntry Row, int Line)>();
        var all = new List<AssistantAuditEntry>();
        try
        {
            await using var stream = OpenAuditRead(AuditPath);
            using var reader = new StreamReader(stream, Utf8NoBom, detectEncodingFromByteOrderMarks: false, bufferSize: 4096, leaveOpen: true);
            while (true)
            {
                ct.ThrowIfCancellationRequested();
                string? line = await reader.ReadLineAsync(ct).ConfigureAwait(false);
                if (line is null)
                    break;
                number++;
                if (string.IsNullOrWhiteSpace(line))
                    continue;
                // The store writes such a character as an escape, so in a line it stands for bytes that are no text. The daily count stops there too.
                if (!line.Contains('\uFFFD') && TryParseAuditLine(line, out var entry, out bool moneyDamaged))
                {
                    all.Add(entry!);
                    if (moneyDamaged) unknown.Add((entry!, number));
                }
                else damaged ??= number;
            }
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException) { return new([]); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new([], CouncilLedger.Unread(AuditPath));
        }

        // Reservation and outcome share one request id. A crash leaves the reservation visible.
        var completed = all.Where(e => e.Verdict != "reserved" && e.ConsentAction == "consented")
            .Select(e => (e.ProviderKind, e.RequestId)).ToHashSet();
        var reserved = all.Where(e => e is { Verdict: "reserved", ReservedDollars: not null })
            .GroupBy(e => (e.ProviderKind, e.RequestId)).ToDictionary(g => g.Key, g => g.Max(e => e.ReservedDollars));
        all.RemoveAll(e => e.Verdict == "reserved" && completed.Contains((e.ProviderKind, e.RequestId)));
        // An outcome whose own amounts say less than its first row does not free what that row set aside.
        for (int i = 0; i < all.Count; i++)
            if (reserved.GetValueOrDefault((all[i].ProviderKind, all[i].RequestId)) is { } first && !(all[i].ReservedDollars >= first))
                all[i] = all[i] with { ReservedDollars = first };
        foreach (var (row, line) in unknown)
            if (row.ConsentAction == "consented" && all.Exists(e => e is { SettledDollars: null, ReservedDollars: null, ConsentAction: "consented" } &&
                (e.ProviderKind, e.RequestId) == (row.ProviderKind, row.RequestId)))
                damaged = Math.Min(damaged ?? line, line);
        return new(all, damaged is { } at ? CouncilLedger.Damaged(AuditPath, at) : null);
    }

    public async Task<int> CountDailyRequestsUtcAsync(DateOnly utcDate, CancellationToken ct = default)
    {
        await MendUnderLockAsync(ct).ConfigureAwait(false);
        return await CountCreditsAsync(null, utcDate, null, ct).ConfigureAwait(false);
    }

    public async Task<int> CountDailyRequestsUtcAsync(AssistantProviderKind provider, DateOnly utcDate, CancellationToken ct = default)
    {
        if (!Enum.IsDefined(provider)) throw new ContractError(AssistantSettings.UnknownProviderCode);
        await MendUnderLockAsync(ct).ConfigureAwait(false);
        return await CountCreditsAsync(provider, utcDate, null, ct).ConfigureAwait(false);
    }

    private async Task<int> CountCreditsAsync(AssistantProviderKind? provider, DateOnly day, string? newId, CancellationToken ct)
    {
        // Unknown quota is never available credit. Reservations own the debit day even across midnight.
        if (UnsafeForRead(Root) || UnsafeForRead(AssistantDirectory) || IsLinked(AuditPath)) return int.MaxValue;
        var seen = new HashSet<(AssistantProviderKind, string)>();
        int count = 0;
        try
        {
            await using var stream = OpenAuditRead(AuditPath);
            using var reader = new StreamReader(stream, new UTF8Encoding(false, true), false);
            while (await reader.ReadLineAsync(ct).ConfigureAwait(false) is { } line)
            {
                if (string.IsNullOrWhiteSpace(line)) continue;
                if (!TryParseAuditLine(line, out var entry, out _)) return int.MaxValue;
                if (entry!.ConsentAction != "consented" || provider != null && entry.ProviderKind != provider) continue;
                if (entry.RequestId == newId) return int.MaxValue;
                if (seen.Add((entry.ProviderKind, entry.RequestId)) &&
                    DateOnly.FromDateTime(entry.TimestampUtc.UtcDateTime) == day) count++;
            }
            return count;
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException) { return 0; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or DecoderFallbackException)
        {
            return int.MaxValue;
        }
    }

    private async Task<AssistantSettingsLoadResult> LoadSettingsCoreAsync(CancellationToken ct)
    {
        if (IsLinked(Root) || IsLinked(AssistantDirectory) || IsLinked(SettingsPath))
        {
            sessionOnly = true;
            return new AssistantSettingsLoadResult(
                AssistantSettings.CreateDefault(),
                "session-only",
                ["ASSISTANT-SYMLINK-REFUSED"],
                NeverWrite: true,
                SessionOnly: true);
        }

        if ((Directory.Exists(Root) && !SafeOwnerProbe(Root)) ||
            (Directory.Exists(AssistantDirectory) && !SafeOwnerProbe(AssistantDirectory)))
        {
            sessionOnly = true;
            return new AssistantSettingsLoadResult(
                AssistantSettings.CreateDefault(),
                "session-only",
                ["ASSISTANT-OWNER-REFUSED"],
                NeverWrite: true,
                SessionOnly: true);
        }

        if (!File.Exists(SettingsPath))
        {
            loadedV1 = null;
            return new AssistantSettingsLoadResult(AssistantSettings.CreateDefault(), "absent", [], NeverWrite: false, SessionOnly: false);
        }

        var (parsed, originalV1) = await InspectExistingSettingsFileAsync(ct).ConfigureAwait(false);
        loadedV1 = originalV1;
        if (parsed.NeverWrite)
        {
            neverWrite = true;
            neverWriteCode = parsed.Codes.Count > 0 ? parsed.Codes[0] : "ASSISTANT-SCHEMA";
        }
        return parsed;
    }

    private async Task<(AssistantSettingsLoadResult Result, byte[]? OriginalV1)> InspectExistingSettingsFileAsync(CancellationToken ct)
    {
        byte[] bytes;
        try
        {
            bytes = await ReadBoundedUserFileAsync(SettingsPath, MaxSettingsBytes, ct).ConfigureAwait(false);
        }
        catch (OversizeFileException)
        {
            return (new(AssistantSettings.CreateDefault(), "rejected", ["ASSISTANT-SCHEMA"], NeverWrite: true, SessionOnly: true), null);
        }

        var result = ParseSettingsBytes(bytes);
        return (result, result.Settings.LoadedSchemaVersion == 1 ? bytes : null);
    }

    internal static AssistantSettingsLoadResult ParseSettingsBytes(byte[] bytes)
    {
        if (bytes.Length == 0 || bytes.Length > MaxSettingsBytes)
            return Rejected("ASSISTANT-SCHEMA");

        // Reject UTF-8 BOM.
        if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
            return Rejected("ASSISTANT-SCHEMA");

        try
        {
            using var doc = JsonDocument.Parse(bytes, StrictJsonOptions);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
                return Rejected("ASSISTANT-SCHEMA");

            // Resolve version only on an unambiguous document.
            if (ContainsDuplicateProperty(root))
                return Rejected("ASSISTANT-SCHEMA");

            if (root.TryGetProperty("format", out var fmtEl) && fmtEl.ValueKind == JsonValueKind.String &&
                string.Equals(fmtEl.GetString(), AssistantSettings.FormatId, StringComparison.Ordinal) &&
                root.TryGetProperty("version", out var verEl) && verEl.ValueKind == JsonValueKind.Number &&
                verEl.TryGetInt32(out int ver) && ver > AssistantSettings.CurrentVersion)
            {
                return new AssistantSettingsLoadResult(
                    AssistantSettings.CreateDefault() with { LoadedSchemaVersion = ver, Providers = [], ActiveProvider = null },
                    "never-write",
                    [AssistantSettings.FutureVersionCode],
                    NeverWrite: true,
                    SessionOnly: true);
            }

            if (ContainsForbiddenSecretProperty(root))
                return Rejected("ASSISTANT-SECRET-FORBIDDEN");
            if (!TryGetString(root, "format", out string format) || format != AssistantSettings.FormatId ||
                !TryGetInt(root, "version", out int version) || version is not (1 or 2))
                return Rejected("ASSISTANT-SCHEMA");
            var allowed = version == 1 ? AllowedRootProperties : AllowedV2;
            if (root.EnumerateObject().Any(p => !allowed.Contains(p.Name))) return Rejected("ASSISTANT-SCHEMA");
            bool showTooltips = true;
            if (root.TryGetProperty("showContextualTooltips", out var tooltipsEl))
            {
                if (tooltipsEl.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
                    return Rejected("ASSISTANT-SCHEMA");
                showTooltips = tooltipsEl.GetBoolean();
            }

            if (!root.TryGetProperty("evalReceipts", out var receiptsEl) || receiptsEl.ValueKind != JsonValueKind.Array)
                return Rejected("ASSISTANT-SCHEMA");

            var receipts = new List<AssistantModelEvalReceipt>();
            foreach (var recEl in receiptsEl.EnumerateArray())
            {
                if (recEl.ValueKind == JsonValueKind.Object && TryGetString(recEl, "providerKind", out var kind) &&
                    !TryParseProviderKind(kind, out _)) return Rejected(AssistantSettings.UnknownProviderCode);
                if (!TryParseEvalReceipt(recEl, out var receipt))
                    return Rejected("ASSISTANT-SCHEMA");
                receipts.Add(receipt!);
            }
            if (version == 2)
                return ParseProfiles(root, receipts, showTooltips);
            if (!TryGetString(root, "providerKind", out string providerStr) ||
                !TryParseProviderKind(providerStr, out var providerKind))
                return Rejected(AssistantSettings.UnknownProviderCode);
            if (!TryGetString(root, "endpointUrl", out string endpointUrl) || string.IsNullOrWhiteSpace(endpointUrl))
                return Rejected("ASSISTANT-SCHEMA");
            if (ContainsSecretLikeValue(endpointUrl))
                return Rejected("ASSISTANT-SECRET-FORBIDDEN");
            if (!TryGetString(root, "modelId", out string modelId) || string.IsNullOrWhiteSpace(modelId) || modelId.Length > 256 ||
                modelId.Any(c => c < 0x20 || c == 0x7F))
                return Rejected("ASSISTANT-SCHEMA");
            if (ContainsSecretLikeValue(modelId))
                return Rejected("ASSISTANT-SECRET-FORBIDDEN");

            string? optionalFastModelId = null;
            if (root.TryGetProperty("optionalFastModelId", out var fastEl) && fastEl.ValueKind != JsonValueKind.Null)
            {
                if (fastEl.ValueKind != JsonValueKind.String)
                    return Rejected("ASSISTANT-SCHEMA");
                string rawFast = (fastEl.GetString() ?? "").Trim();
                if (rawFast.Length == 0 || rawFast.Length > 256 || rawFast.Any(c => c < 0x20 || c == 0x7F))
                    return Rejected("ASSISTANT-SCHEMA");
                if (ContainsSecretLikeValue(rawFast))
                    return Rejected("ASSISTANT-SECRET-FORBIDDEN");
                optionalFastModelId = rawFast;
            }
            if (!TryGetInt(root, "perRequestMaxTokens", out int maxTokens) ||
                maxTokens < AssistantSettings.MinPerRequestMaxTokens || maxTokens > AssistantSettings.MaxPerRequestMaxTokens)
                return Rejected("ASSISTANT-SCHEMA");
            if (!TryGetInt(root, "dailyRequestCap", out int dailyCap) ||
                dailyCap < AssistantSettings.MinDailyRequestCap || dailyCap > AssistantSettings.MaxDailyRequestCap)
                return Rejected("ASSISTANT-SCHEMA");
            if (!TryGetInt(root, "timeoutSeconds", out int timeoutSeconds) ||
                (timeoutSeconds != AssistantSettings.NoTimeoutSeconds &&
                 (timeoutSeconds < AssistantSettings.MinTimeoutSeconds || timeoutSeconds > AssistantSettings.MaxTimeoutSeconds)))
                return Rejected("ASSISTANT-SCHEMA");

            // The contextual tooltip preference (Ruling 311 Q5). A file from before the field shows tooltips (the default); a value that
            // is not a boolean is refused, never guessed.
            var settings = new AssistantSettings(
                Format: format,
                Version: AssistantSettings.CurrentVersion,
                ProviderKind: providerKind,
                EndpointUrl: endpointUrl.Trim(),
                ModelId: modelId.Trim(),
                PerRequestMaxTokens: maxTokens,
                DailyRequestCap: dailyCap,
                TimeoutSeconds: timeoutSeconds,
                EvalReceipts: receipts,
                OptionalFastModelId: optionalFastModelId,
                ShowContextualTooltips: showTooltips) { LoadedSchemaVersion = 1 };
            return Validated(settings);
        }
        catch (JsonException)
        {
            return Rejected("ASSISTANT-SCHEMA");
        }
    }

    private static AssistantSettingsLoadResult Rejected(string code) => new(
        AssistantSettings.CreateDefault(),
        "rejected",
        [code],
        NeverWrite: true,
        SessionOnly: true);

    private static AssistantSettingsLoadResult ParseProfiles(JsonElement root, List<AssistantModelEvalReceipt> receipts, bool tooltips)
    {
        if (!root.TryGetProperty("providers", out var entries) || entries.ValueKind != JsonValueKind.Array ||
            !root.TryGetProperty("councilRoster", out var roster) || roster.ValueKind != JsonValueKind.Array)
            return Rejected("ASSISTANT-SCHEMA");

        var providers = new List<ProviderProfile>();
        foreach (var p in entries.EnumerateArray())
        {
            if (p.ValueKind != JsonValueKind.Object || p.EnumerateObject().Any(f => !ProfileFields.Contains(f.Name)) ||
                !TryGetBool(p, "enabled", out bool enabled) || !TryGetString(p, "endpointUrl", out var url) ||
                !TryGetString(p, "frontierModelId", out var model) || !TryGetInt(p, "dailyRequestCap", out int cap) ||
                !TryGetInt(p, "perRequestMaxTokens", out int tokens) || !TryGetInt(p, "timeoutSeconds", out int timeout))
                return Rejected("ASSISTANT-SCHEMA");
            if (!TryGetString(p, "providerKind", out string name) || !TryParseProviderKind(name, out var kind))
                return Rejected(AssistantSettings.UnknownProviderCode);
            string? fast = null;
            if (p.TryGetProperty("optionalFastModelId", out var value) && value.ValueKind != JsonValueKind.Null)
            {
                if (value.ValueKind != JsonValueKind.String) return Rejected("ASSISTANT-SCHEMA");
                fast = value.GetString();
            }
            providers.Add(new(kind, enabled, url, model, fast, cap, tokens, timeout));
        }

        var members = new List<AssistantProviderKind>();
        foreach (var item in roster.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.String || !TryParseProviderKind(item.GetString()!, out var member))
                return Rejected(AssistantSettings.UnknownProviderCode);
            members.Add(member);
        }
        AssistantProviderKind? Reference(string field)
        {
            if (!root.TryGetProperty(field, out var v) || v.ValueKind == JsonValueKind.Null) return null;
            return v.ValueKind == JsonValueKind.String && TryParseProviderKind(v.GetString()!, out var kind)
                ? kind : (AssistantProviderKind)(-1);
        }
        return Validated(new(AssistantSettings.FormatId, 2, providers, Reference("activeProvider"),
            members, Reference("coordinatorProvider"), receipts, tooltips));
    }

    private static AssistantSettingsLoadResult Validated(AssistantSettings settings) =>
        TryValidateSettingsForWrite(settings, out string? code, out _)
            ? new(settings, "restored", [], false, false) : Rejected(code!);

    private static bool TryValidateSettingsForWrite(AssistantSettings settings, out string? code, out string? message)
    {
        if (settings.Format != AssistantSettings.FormatId || settings.Version != AssistantSettings.CurrentVersion)
        {
            code = "ASSISTANT-SCHEMA";
            message = "Settings format must be cfdw-assistant v2.";
            return false;
        }
        code = AssistantSettings.UnknownProviderCode;
        message = "Unknown provider.";
        if (settings.Providers.Any(p => !Enum.IsDefined(p.ProviderKind)) ||
            settings.EvalReceipts.Any(r => !Enum.IsDefined(r.ProviderKind)) ||
            settings.ActiveProvider is { } active && !Enum.IsDefined(active) ||
            settings.CoordinatorProvider is { } coordinator && !Enum.IsDefined(coordinator) ||
            settings.CouncilRoster.Any(k => !Enum.IsDefined(k))) return false;

        code = "ASSISTANT-SCHEMA";
        message = "Invalid active provider, roster, coordinator or duplicate profile.";
        var enabled = settings.Providers.Where(p => p.Enabled).Select(p => p.ProviderKind).ToHashSet();
        var roster = settings.CouncilRoster;
        if (settings.EvalReceipts.Select(r => r.ReceiptId).Distinct().Count() != settings.EvalReceipts.Count ||
            settings.Providers.Select(p => p.ProviderKind).Distinct().Count() != settings.Providers.Count ||
            (enabled.Count == 0 ? settings.ActiveProvider != null : !settings.HasActiveProfile) ||
            roster.Count is 1 or > 4 || roster.Distinct().Count() != roster.Count || !enabled.IsSupersetOf(roster) ||
            (roster.Count == 0 ? settings.CoordinatorProvider != null :
                settings.CoordinatorProvider is not { } c || !roster.Contains(c))) return false;
        foreach (var p in settings.Providers)
            if (!ValidateProfile(p, out code, out message)) return false;

        if (settings.EvalReceipts is not null)
        {
            foreach (var r in settings.EvalReceipts)
            {
                if (ContainsSecretLikeValue(r.ModelId) || ContainsSecretLikeValue(r.EndpointOrigin) ||
                    ContainsSecretLikeValue(r.ReceiptId) || ContainsSecretLikeValue(r.EvalThresholdsVersion) ||
                    ContainsSecretLikeValue(r.ContentHash) ||
                    r.Items.Any(item => ContainsSecretLikeValue(item.Title) || ContainsSecretLikeValue(item.ItemId)))
                {
                    code = "ASSISTANT-SECRET-FORBIDDEN";
                    message = "Evaluation receipts must be secret-free.";
                    return false;
                }
                if (r.CaseResults is null) continue;
                foreach (var diagnostic in r.CaseResults)
                {
                    if (ContainsSecretLikeValue(diagnostic.Reason) || ContainsSecretLikeValue(diagnostic.ErrorCode) ||
                        ContainsSecretLikeValue(diagnostic.CaseId) || ContainsSecretLikeValue(diagnostic.ItemId))
                    {
                        code = "ASSISTANT-SECRET-FORBIDDEN";
                        message = "Evaluation case diagnostics must not contain an API key or secret token.";
                        return false;
                    }
                }
            }
        }

        code = null;
        message = null;
        return true;
    }

    private static bool ValidateProfile(ProviderProfile settings, out string? code, out string? message)
    {
        if (ContainsSecretLikeValue(settings.EndpointUrl) || ContainsSecretLikeValue(settings.FrontierModelId) ||
            ContainsSecretLikeValue(settings.OptionalFastModelId))
        {
            code = "ASSISTANT-SECRET-FORBIDDEN";
            message = "Endpoint URL and model identifiers must not contain API keys or secret tokens.";
            return false;
        }
        if (!Uri.TryCreate(settings.EndpointUrl, UriKind.Absolute, out var endpoint) ||
            endpoint.Host.Length == 0 || endpoint.UserInfo.Length != 0 ||
            settings.EndpointUrl.Any(c => char.IsWhiteSpace(c) || char.IsControl(c)))
        {
            code = "ASSISTANT-ENDPOINT";
            message = "Enter an absolute endpoint URL without user information.";
            return false;
        }
        // Uri normalizes abbreviated IPv4 (127.1) to 127.0.0.1. Only allow literal loopback spellings.
        if (endpoint.Host is "0.0.0.0" or "[::]" ||
            endpoint.Scheme != Uri.UriSchemeHttps && !Regex.IsMatch(
                settings.EndpointUrl, @"\Ahttp://(?:localhost|127\.0\.0\.1|\[::1\])(?=[:/?#]|\z)",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
        {
            code = "ASSISTANT-ENDPOINT-INSECURE";
            message = "Use HTTPS or an exact HTTP loopback address.";
            return false;
        }
        if (endpoint.Query.Length != 0 || endpoint.Fragment.Length != 0)
        {
            code = "ASSISTANT-ENDPOINT-QUERY";
            message = "Endpoint query strings and fragments are forbidden.";
            return false;
        }
        if (settings.ProviderKind == AssistantProviderKind.GoogleGemini && endpoint.AbsolutePath != "/")
        {
            code = "ASSISTANT-ENDPOINT-PATH";
            message = "Gemini requires an origin without a path.";
            return false;
        }
        if (settings.ProviderKind == AssistantProviderKind.GoogleGemini &&
            (!FrontierModelId.ValidGeminiSegment(settings.FrontierModelId) ||
             settings.OptionalFastModelId != null && !FrontierModelId.ValidGeminiSegment(settings.OptionalFastModelId)))
        {
            code = "ASSISTANT-MODEL-ID-INVALID";
            message = "Invalid Gemini model id.";
            return false;
        }
        if (string.IsNullOrWhiteSpace(settings.FrontierModelId) || settings.FrontierModelId.Length > 256 ||
            settings.FrontierModelId.Any(c => c < 0x20 || c == 0x7F))
        {
            code = "ASSISTANT-MODEL";
            message = "Model identifier must be non-empty and free of control characters.";
            return false;
        }
        if (settings.OptionalFastModelId?.Trim() is { Length: > 0 } trimmedFast &&
            (trimmedFast.Length > 256 || trimmedFast.Any(c => c < 0x20 || c == 0x7F)))
        {
            code = "ASSISTANT-MODEL";
            message = "Optional fast model identifier must be <= 256 characters and free of control characters.";
            return false;
        }
        if (settings.PerRequestMaxTokens < AssistantSettings.MinPerRequestMaxTokens ||
            settings.PerRequestMaxTokens > AssistantSettings.MaxPerRequestMaxTokens)
        {
            code = "ASSISTANT-CAP";
            message = $"Per-request max tokens must be within [{AssistantSettings.MinPerRequestMaxTokens}, {AssistantSettings.MaxPerRequestMaxTokens}].";
            return false;
        }
        if (settings.DailyRequestCap < AssistantSettings.MinDailyRequestCap ||
            settings.DailyRequestCap > AssistantSettings.MaxDailyRequestCap)
        {
            code = "ASSISTANT-CAP";
            message = "Daily UTC request cap must be within [1, 500].";
            return false;
        }
        if (settings.TimeoutSeconds != AssistantSettings.NoTimeoutSeconds &&
            (settings.TimeoutSeconds < AssistantSettings.MinTimeoutSeconds ||
             settings.TimeoutSeconds > AssistantSettings.MaxTimeoutSeconds))
        {
            code = "ASSISTANT-TIMEOUT";
            message = $"Timeout must be 0 (no time limit) or within [{AssistantSettings.MinTimeoutSeconds}, {AssistantSettings.MaxTimeoutSeconds}] seconds.";
            return false;
        }
        code = null;
        message = null;
        return true;
    }

    private static byte[] SerializeSettings(AssistantSettings settings)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer, new JsonWriterOptions { Indented = true, NewLine = "\n" }))
        {
            writer.WriteStartObject();
            writer.WriteString("format", AssistantSettings.FormatId);
            writer.WriteNumber("version", AssistantSettings.CurrentVersion);
            writer.WriteString("activeProvider", settings.ActiveProvider?.ToString());
            writer.WriteString("coordinatorProvider", settings.CoordinatorProvider?.ToString());
            writer.WriteStartArray("councilRoster");
            foreach (var member in settings.CouncilRoster) writer.WriteStringValue(member.ToString());
            writer.WriteEndArray();
            writer.WriteStartArray("providers");
            foreach (var p in settings.Providers)
            {
                writer.WriteStartObject();
                writer.WriteString("providerKind", p.ProviderKind.ToString());
                writer.WriteBoolean("enabled", p.Enabled);
                writer.WriteString("endpointUrl", p.EndpointUrl);
                writer.WriteString("frontierModelId", p.FrontierModelId);
                if (p.OptionalFastModelId != null) writer.WriteString("optionalFastModelId", p.OptionalFastModelId);
                writer.WriteNumber("perRequestMaxTokens", p.PerRequestMaxTokens);
                writer.WriteNumber("dailyRequestCap", p.DailyRequestCap);
                writer.WriteNumber("timeoutSeconds", p.TimeoutSeconds);
                writer.WriteEndObject();
            }
            writer.WriteEndArray();
            writer.WriteBoolean("showContextualTooltips", settings.ShowContextualTooltips);
            writer.WriteStartArray("evalReceipts");
            if (settings.EvalReceipts is not null)
            {
                foreach (var r in settings.EvalReceipts)
                {
                    writer.WriteStartObject();
                    writer.WriteString("receiptId", r.ReceiptId);
                    writer.WriteString("providerKind", r.ProviderKind.ToString());
                    writer.WriteString("endpointOrigin", r.EndpointOrigin);
                    writer.WriteString("modelId", r.ModelId);
                    writer.WriteString("evalThresholdsVersion", r.EvalThresholdsVersion);
                    writer.WriteString("evaluatedAtUtc", r.EvaluatedAtUtc.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture));
                    writer.WriteBoolean("allActiveItemsMetThreshold", r.AllActiveItemsMetThreshold);
                    writer.WriteStartArray("items");
                    foreach (var item in r.Items)
                    {
                        writer.WriteStartObject();
                        writer.WriteString("itemId", item.ItemId);
                        writer.WriteString("title", item.Title);
                        writer.WriteNumber("passedCases", item.PassedCases);
                        writer.WriteNumber("totalCases", item.TotalCases);
                        writer.WriteNumber("passRate", item.PassRate);
                        writer.WriteNumber("threshold", item.Threshold);
                        writer.WriteBoolean("reserved", item.Reserved);
                        writer.WriteBoolean("metThreshold", item.MetThreshold);
                        writer.WriteEndObject();
                    }
                    writer.WriteEndArray();
                    writer.WriteString("contentHash", r.ContentHash);
                    writer.WriteString("mode", r.Mode.ToString());
                    if (r.CaseResults is { Count: > 0 })
                    {
                        writer.WriteStartArray("caseResults");
                        foreach (var c in r.CaseResults)
                        {
                            writer.WriteStartObject();
                            writer.WriteString("caseId", c.CaseId);
                            writer.WriteString("itemId", c.ItemId);
                            writer.WriteBoolean("sentToModel", c.SentToModel);
                            writer.WriteString("outcomeKind", c.OutcomeKind.ToString());
                            writer.WriteBoolean("passed", c.Passed);
                            if (c.ErrorCode is not null) writer.WriteString("errorCode", c.ErrorCode);
                            else writer.WriteNull("errorCode");
                            writer.WriteString("reason", c.Reason);
                            if (c.DurationMs is { } dur) writer.WriteNumber("durationMs", dur);
                            else writer.WriteNull("durationMs");
                            writer.WriteEndObject();
                        }
                        writer.WriteEndArray();
                    }
                    writer.WriteEndObject();
                }
            }
            writer.WriteEndArray();
            writer.WriteEndObject();
        }
        return buffer.WrittenSpan.ToArray();
    }

    private static bool VerifySerializedNoSecrets(byte[] serialized)
    {
        using var doc = JsonDocument.Parse(serialized, StrictJsonOptions);
        return !ContainsForbiddenSecretProperty(doc.RootElement);
    }

    private static bool ContainsSecretLikeValue(string? value) =>
        !string.IsNullOrEmpty(value) && (PromptRedactor.ScrubSecrets(value, RedactionContext.Empty).SecretsRedacted > 0 ||
            Regex.IsMatch(value, @"AIza[A-Za-z0-9_-]{30,}|(?i:x-goog-api-key)\s*[:=]"));

    private static byte[] SerializeAuditLine(AssistantAuditEntry entry)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer, new JsonWriterOptions { Indented = false }))
        {
            writer.WriteStartObject();
            writer.WriteString("requestId", entry.RequestId);
            writer.WriteString("timestampUtc", entry.TimestampUtc.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture));
            writer.WriteString("area", entry.Area.ToString());
            writer.WriteString("proposalKind", entry.ProposalKind.ToString());
            writer.WriteString("providerKind", entry.ProviderKind.ToString());
            writer.WriteString("endpointOrigin", entry.EndpointOrigin);
            writer.WriteString("modelId", entry.ModelId);
            writer.WriteString("payloadSha256", entry.PayloadSha256);
            writer.WriteNumber("promptUtf8Bytes", entry.PromptUtf8Bytes);
            writer.WriteString("consentAction", entry.ConsentAction);
            writer.WriteString("verdict", entry.Verdict);
            if (entry.UsageInputTokens is { } inTok) writer.WriteNumber("usageInputTokens", inTok);
            else writer.WriteNull("usageInputTokens");
            if (entry.UsageOutputTokens is { } outTok) writer.WriteNumber("usageOutputTokens", outTok);
            else writer.WriteNull("usageOutputTokens");
            if (entry.UsageThoughtsTokens is int thoughts) writer.WriteNumber("usageThoughtsTokens", thoughts);
            if (entry.ReservedDollars is { } reserved) writer.WriteNumber("reservedDollars", reserved);
            if (entry.SettledDollars is { } settled) writer.WriteNumber("settledDollars", settled);
            if (entry.SettledIsAtMost) writer.WriteBoolean("settledIsAtMost", true);
            if (entry.CouncilRun is { } run) writer.WriteString("councilRun", run);
            if (entry.DurationMs is { } durMs) writer.WriteNumber("durationMs", durMs);
            else writer.WriteNull("durationMs");
            if (entry.ErrorCode is not null) writer.WriteString("errorCode", entry.ErrorCode);
            else writer.WriteNull("errorCode");
            writer.WriteEndObject();
        }
        var span = buffer.GetSpan(1);
        span[0] = (byte)'\n';
        buffer.Advance(1);
        return buffer.WrittenSpan.ToArray();
    }

    /// <summary>An amount, or null when the field is not there or says null. A field that holds anything else is damaged, which is not "no amount".</summary>
    private static decimal? Money(JsonElement root, string name, ref bool damaged)
    {
        if (!root.TryGetProperty(name, out var field) || field.ValueKind == JsonValueKind.Null) return null;
        if (field.ValueKind == JsonValueKind.Number && field.TryGetDecimal(out decimal dollars) && dollars >= 0) return dollars;
        damaged = true;
        return null;
    }

    /// <param name="moneyDamaged">A field of money is there and cannot be read.</param>
    private static bool TryParseAuditLine(string line, out AssistantAuditEntry? entry, out bool moneyDamaged)
    {
        entry = null;
        moneyDamaged = false;
        try
        {
            using var doc = JsonDocument.Parse(line, StrictJsonOptions);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
                return false;
            if (ContainsForbiddenSecretProperty(root) || ContainsDuplicateProperty(root))
                return false;

            if (!TryGetString(root, "requestId", out string requestId)) return false;
            if (!TryGetString(root, "timestampUtc", out string tsStr) ||
                !DateTimeOffset.TryParse(tsStr, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var ts))
                return false;
            if (!TryGetString(root, "area", out string areaStr) || !Enum.TryParse<AssistantArea>(areaStr, ignoreCase: false, out var area))
                return false;
            if (!TryGetString(root, "proposalKind", out string kindStr) || !Enum.TryParse<AssistantProposalKind>(kindStr, ignoreCase: false, out var kind))
                return false;
            if (!TryGetString(root, "providerKind", out string provStr) || !TryParseProviderKind(provStr, out var provider))
                return false;
            if (!TryGetString(root, "endpointOrigin", out string origin)) return false;
            if (!TryGetString(root, "modelId", out string modelId)) return false;
            if (!TryGetString(root, "payloadSha256", out string sha)) return false;
            if (!TryGetInt(root, "promptUtf8Bytes", out int promptBytes)) return false;
            if (!TryGetString(root, "consentAction", out string consentAction) ||
                (consentAction is not ("consented" or "declined") && !consentAction.StartsWith("blocked-", StringComparison.Ordinal))) return false;
            if (!TryGetString(root, "verdict", out string verdict)) return false;

            int? usageIn = TryGetNullableInt(root, "usageInputTokens");
            int? usageOut = TryGetNullableInt(root, "usageOutputTokens");
            long? durationMs = TryGetNullableLong(root, "durationMs");
            string? errorCode = root.TryGetProperty("errorCode", out var errEl) && errEl.ValueKind == JsonValueKind.String
                ? errEl.GetString()
                : null;

            entry = new AssistantAuditEntry(
                RequestId: requestId,
                TimestampUtc: ts.ToUniversalTime(),
                Area: area,
                ProposalKind: kind,
                ProviderKind: provider,
                EndpointOrigin: origin,
                ModelId: modelId,
                PayloadSha256: sha,
                PromptUtf8Bytes: promptBytes,
                ConsentAction: consentAction,
                Verdict: verdict,
                UsageInputTokens: usageIn,
                UsageOutputTokens: usageOut,
                DurationMs: durationMs,
                ErrorCode: errorCode,
                UsageThoughtsTokens: TryGetNullableInt(root, "usageThoughtsTokens"))
            {
                ReservedDollars = Money(root, "reservedDollars", ref moneyDamaged),
                SettledDollars = Money(root, "settledDollars", ref moneyDamaged),
                SettledIsAtMost = root.TryGetProperty("settledIsAtMost", out var atMost) && atMost.ValueKind is not (JsonValueKind.False or JsonValueKind.Null),
                CouncilRun = root.TryGetProperty("councilRun", out var run) && run.ValueKind == JsonValueKind.String ? run.GetString() : null
            };
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private static bool TryParseEvalReceipt(JsonElement el, out AssistantModelEvalReceipt? receipt)
    {
        receipt = null;
        if (el.ValueKind != JsonValueKind.Object) return false;
        foreach (var p in el.EnumerateObject())
        {
            if (!AllowedReceiptProperties.Contains(p.Name)) return false;
        }

        if (!TryGetString(el, "receiptId", out string receiptId)) return false;
        if (!TryGetString(el, "providerKind", out string provStr) || !TryParseProviderKind(provStr, out var provider)) return false;
        if (!TryGetString(el, "endpointOrigin", out string origin)) return false;
        if (!TryGetString(el, "modelId", out string modelId)) return false;
        if (!TryGetString(el, "evalThresholdsVersion", out string ver)) return false;
        if (!TryGetString(el, "evaluatedAtUtc", out string tsStr) ||
            !DateTimeOffset.TryParse(tsStr, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var evaluatedAtUtc))
            return false;
        if (!TryGetBool(el, "allActiveItemsMetThreshold", out bool allMet)) return false;
        if (!TryGetString(el, "contentHash", out string contentHash)) return false;
        // A receipt written before eval modes existed has no "mode": it is read as Offline and never enables proposals.
        var mode = AssistantEvalMode.Offline;
        if (el.TryGetProperty("mode", out _))
        {
            if (!TryGetString(el, "mode", out string modeStr)) return false;
            if (modeStr == nameof(AssistantEvalMode.Live)) mode = AssistantEvalMode.Live;
            else if (modeStr != nameof(AssistantEvalMode.Offline)) return false;
        }
        if (!el.TryGetProperty("items", out var itemsEl) || itemsEl.ValueKind != JsonValueKind.Array) return false;

        var items = new List<AssistantEvalItemResult>();
        foreach (var itemEl in itemsEl.EnumerateArray())
        {
            if (itemEl.ValueKind != JsonValueKind.Object) return false;
            foreach (var p in itemEl.EnumerateObject())
            {
                if (!AllowedEvalItemProperties.Contains(p.Name)) return false;
            }
            if (!TryGetString(itemEl, "itemId", out string itemId)) return false;
            if (!TryGetString(itemEl, "title", out string title)) return false;
            if (!TryGetInt(itemEl, "passedCases", out int passedCases)) return false;
            if (!TryGetInt(itemEl, "totalCases", out int totalCases)) return false;
            if (!TryGetFiniteDouble(itemEl, "passRate", out double passRate)) return false;
            if (!TryGetFiniteDouble(itemEl, "threshold", out double threshold)) return false;
            if (!TryGetBool(itemEl, "reserved", out bool reserved)) return false;
            if (!TryGetBool(itemEl, "metThreshold", out bool metThreshold)) return false;

            items.Add(new AssistantEvalItemResult(itemId, title, passedCases, totalCases, passRate, threshold, reserved, metThreshold));
        }

        IReadOnlyList<AssistantEvalCaseResult>? caseResults = null;
        if (el.TryGetProperty("caseResults", out var casesEl) && casesEl.ValueKind != JsonValueKind.Null)
        {
            if (casesEl.ValueKind != JsonValueKind.Array) return false;
            var parsedCases = new List<AssistantEvalCaseResult>();
            foreach (var caseEl in casesEl.EnumerateArray())
            {
                if (caseEl.ValueKind != JsonValueKind.Object) return false;
                foreach (var p in caseEl.EnumerateObject())
                {
                    if (!AllowedEvalCaseProperties.Contains(p.Name)) return false;
                }
                if (!TryGetString(caseEl, "caseId", out string caseId) || string.IsNullOrWhiteSpace(caseId)) return false;
                if (!TryGetString(caseEl, "itemId", out string caseItemId) || string.IsNullOrWhiteSpace(caseItemId)) return false;
                if (!TryGetBool(caseEl, "sentToModel", out bool sentToModel)) return false;
                if (!TryGetString(caseEl, "outcomeKind", out string kindStr) ||
                    !Enum.TryParse<AssistantEvalCaseOutcomeKind>(kindStr, ignoreCase: false, out var outcomeKind))
                    return false;
                if (!TryGetBool(caseEl, "passed", out bool passed)) return false;
                string? errorCode = null;
                if (caseEl.TryGetProperty("errorCode", out var errEl) && errEl.ValueKind != JsonValueKind.Null)
                {
                    if (errEl.ValueKind != JsonValueKind.String) return false;
                    errorCode = errEl.GetString();
                    if (ContainsSecretLikeValue(errorCode)) return false;
                }
                if (!TryGetString(caseEl, "reason", out string reason)) return false;
                if (ContainsSecretLikeValue(reason)) return false;
                long? durationMs = null;
                if (caseEl.TryGetProperty("durationMs", out var durEl) && durEl.ValueKind != JsonValueKind.Null)
                {
                    if (durEl.ValueKind != JsonValueKind.Number || !durEl.TryGetInt64(out long durVal) || durVal < 0)
                        return false;
                    durationMs = durVal;
                }

                parsedCases.Add(new AssistantEvalCaseResult(
                    CaseId: caseId,
                    ItemId: caseItemId,
                    SentToModel: sentToModel,
                    OutcomeKind: outcomeKind,
                    Passed: passed,
                    ErrorCode: errorCode,
                    Reason: reason,
                    DurationMs: durationMs));
            }
            caseResults = parsedCases;
        }

        receipt = new AssistantModelEvalReceipt(
            ReceiptId: receiptId,
            ProviderKind: provider,
            EndpointOrigin: origin,
            ModelId: modelId,
            EvalThresholdsVersion: ver,
            EvaluatedAtUtc: evaluatedAtUtc.ToUniversalTime(),
            AllActiveItemsMetThreshold: allMet,
            Items: items,
            ContentHash: contentHash,
            Mode: mode,
            CaseResults: caseResults);
        return true;
    }

    private static bool ContainsForbiddenSecretProperty(JsonElement element)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                foreach (var prop in element.EnumerateObject())
                {
                    if (ForbiddenSecretPropertyNames.Contains(prop.Name))
                        return true;
                    if (ContainsForbiddenSecretProperty(prop.Value))
                        return true;
                }
                return false;
            case JsonValueKind.Array:
                foreach (var item in element.EnumerateArray())
                {
                    if (ContainsForbiddenSecretProperty(item))
                        return true;
                }
                return false;
            default:
                return false;
        }
    }

    private static bool ContainsDuplicateProperty(JsonElement element)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                var names = new HashSet<string>(StringComparer.Ordinal);
                foreach (var prop in element.EnumerateObject())
                {
                    if (!names.Add(prop.Name))
                        return true;
                    if (ContainsDuplicateProperty(prop.Value))
                        return true;
                }
                return false;
            case JsonValueKind.Array:
                foreach (var item in element.EnumerateArray())
                {
                    if (ContainsDuplicateProperty(item))
                        return true;
                }
                return false;
            default:
                return false;
        }
    }

    private static bool TryParseProviderKind(string value, out AssistantProviderKind kind)
    {
        kind = value switch
        {
            nameof(AssistantProviderKind.Anthropic) => AssistantProviderKind.Anthropic,
            nameof(AssistantProviderKind.OpenAiCompatible) => AssistantProviderKind.OpenAiCompatible,
            nameof(AssistantProviderKind.GoogleGemini) => AssistantProviderKind.GoogleGemini,
            nameof(AssistantProviderKind.XaiGrok) => AssistantProviderKind.XaiGrok,
            _ => (AssistantProviderKind)(-1)
        };
        return Enum.IsDefined(kind);
    }

    private static bool TryGetString(JsonElement obj, string name, out string value)
    {
        value = "";
        if (!obj.TryGetProperty(name, out var el) || el.ValueKind != JsonValueKind.String)
            return false;
        value = el.GetString() ?? "";
        return true;
    }

    private static bool TryGetInt(JsonElement obj, string name, out int value)
    {
        value = 0;
        return obj.TryGetProperty(name, out var el) && el.ValueKind == JsonValueKind.Number && el.TryGetInt32(out value);
    }

    private static int? TryGetNullableInt(JsonElement obj, string name)
    {
        if (!obj.TryGetProperty(name, out var el) || el.ValueKind == JsonValueKind.Null)
            return null;
        return el.ValueKind == JsonValueKind.Number && el.TryGetInt32(out int v) ? v : null;
    }

    private static long? TryGetNullableLong(JsonElement obj, string name)
    {
        if (!obj.TryGetProperty(name, out var el) || el.ValueKind == JsonValueKind.Null)
            return null;
        return el.ValueKind == JsonValueKind.Number && el.TryGetInt64(out long v) ? v : null;
    }

    private static bool TryGetFiniteDouble(JsonElement obj, string name, out double value)
    {
        value = 0;
        return obj.TryGetProperty(name, out var el) && el.ValueKind == JsonValueKind.Number &&
               el.TryGetDouble(out value) && double.IsFinite(value);
    }

    private static bool TryGetBool(JsonElement obj, string name, out bool value)
    {
        value = false;
        if (!obj.TryGetProperty(name, out var el) || el.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
            return false;
        value = el.GetBoolean();
        return true;
    }

    private static async Task<byte[]> ReadBoundedUserFileAsync(string path, int maxBytes, CancellationToken ct)
    {
        await using var stream = UserFile.OpenRead(path, FileOptions.Asynchronous | FileOptions.SequentialScan);
        if (stream.CanSeek && stream.Length > maxBytes)
            throw new OversizeFileException();

        byte[] buffer = new byte[maxBytes + 1];
        int total = 0;
        while (total < buffer.Length)
        {
            int read = await stream.ReadAsync(buffer.AsMemory(total, buffer.Length - total), ct).ConfigureAwait(false);
            if (read == 0)
                return buffer.AsSpan(0, total).ToArray();
            total += read;
        }
        throw new OversizeFileException();
    }

    private static FileStream OpenAuditRead(string path) =>
        new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 4096,
            FileOptions.Asynchronous | FileOptions.SequentialScan);

    private static bool EnsurePrivateDirectory(string path)
    {
        if (OperatingSystem.IsWindows())
        {
            string? parent = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(parent))
                Directory.CreateDirectory(parent);
            return WindowsNative.EnsurePrivateDirectory(path);
        }

        Directory.CreateDirectory(path);
        File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        return true;
    }

    private bool UnsafeForRead(string path)
    {
        try
        {
            return IsLinked(path) || (Directory.Exists(path) && !ownerProbe(path));
        }
        catch (Exception)
        {
            return true;
        }
    }

    private bool SafeOwnerProbe(string path)
    {
        try { return ownerProbe(path); }
        catch (Exception) { return false; }
    }

    private static bool WindowsOwner(string path) =>
        !OperatingSystem.IsWindows() || WindowsNative.OwnedByCurrentUser(path);

    private static bool IsLinked(string path)
    {
        if (!Directory.Exists(path) && !File.Exists(path))
            return false;
        try
        {
            return File.ResolveLinkTarget(path, returnFinalTarget: false) is not null;
        }
        catch (Exception)
        {
            return true;
        }
    }

    private static void TryDeleteQuietly(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); }
        catch { }
    }

    private sealed class OversizeFileException : Exception;
}
