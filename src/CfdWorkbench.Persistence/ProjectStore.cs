using CfdWorkbench.Core;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;

[assembly: InternalsVisibleTo("CfdWorkbench.Core.Tests")]
[assembly: InternalsVisibleTo("CfdWorkbench.Desktop.Tests")]
namespace CfdWorkbench.Persistence;

public sealed class SaveRequest
{
    private readonly byte[] image;
    public SaveRequest(byte[] image, string? expectedDiskSha256, string operationId)
    {
        if (image.Length > NativeProject.MaxBytes) throw new ContractError("DOC-SIZE");
        if (expectedDiskSha256 is not null && !Regex.IsMatch(expectedDiskSha256, @"\A[0-9a-f]{64}\z")) throw new ContractError("DOC-HASH");
        if (!Guid.TryParseExact(operationId, "D", out _)) throw new ContractError("DOC-OPERATION");
        this.image = image.ToArray(); ExpectedDiskSha256 = expectedDiskSha256; OperationId = operationId;
    }
    public byte[] Image => image.ToArray();
    public string? ExpectedDiskSha256 { get; }
    public string OperationId { get; }
    public bool CreateOnly => ExpectedDiskSha256 is null;
}

/// <summary>DurabilityConfirmed means file fsync and final-directory fsync succeeded after owned cleanup;
/// on Windows it means the temp-file FlushFileBuffers, the atomic rename and owned cleanup succeeded (Ruling 135).
/// It is not a hardware power-loss guarantee. An uncertain result requires reopen/compare before retry.</summary>
public sealed record SaveResult(string Code, string? PublishedSha256, bool PublicationKnown, bool DurabilityConfirmed)
{
    /// <summary>Machine-readable refusal cause, when known. "non-ntfs" comes only from the volume filesystem check.</summary>
    public string? UnsupportedReason { get; init; }
}
/// <summary>Where an opened document lives (design windows-store-recovery 2.1): a read-only OneDrive document is never saved in place.</summary>
public enum DocumentOrigin { Local, OneDriveReadOnly }

public sealed class ReadResult(byte[] image, string diskSha256, DocumentOrigin origin = DocumentOrigin.Local)
{
    private readonly byte[] image = image.ToArray();
    public byte[] Image => image.ToArray();
    public string DiskSha256 { get; } = diskSha256;
    public DocumentOrigin Origin { get; } = origin;
}
public interface IProjectStore : IDisposable
{
    Task<SaveResult> SaveAsync(string path, SaveRequest request, CancellationToken cancellation = default);
    Task<ReadResult> ReadAsync(string path, CancellationToken cancellation = default);
    /// <summary>Removes the leftovers of an unfinished save beside <paramref name="path"/> (design windows-store-recovery 2.2 to 2.4). A store with no such recovery fails with DOC-UNSUPPORTED-PERSISTENCE.</summary>
    Task<ClearResult> ClearUnfinishedSaveAsync(string path, CancellationToken cancellation = default) =>
        Task.FromResult(new ClearResult(ClearOutcome.Failed, "DOC-UNSUPPORTED-PERSISTENCE", 0));
}

public sealed class ProjectStore : IProjectStore, IDisposable
{
    private readonly StoreHooks? hooks;
    private readonly AuthoringSession telemetry;
    private readonly bool ownsTelemetry;
    private readonly object lifecycle = new();
    private bool disposed;
    public ProjectStore() { telemetry = new(); ownsTelemetry = true; }
    public ProjectStore(AuthoringSession session) { telemetry = session; }
    internal ProjectStore(StoreHooks hooks) : this() { this.hooks = hooks; }
    public IReadOnlyList<SessionEvent> ReadLocalEvents() => telemetry.ReadLocalEvents();
    public void Dispose() { lock (lifecycle) { disposed = true; if (ownsTelemetry) telemetry.Dispose(); } }
    public Task<SaveResult> SaveAsync(string path, SaveRequest request, CancellationToken cancellation = default)
    {
        lock (lifecycle)
        {
            if (disposed) return Task.FromResult(new SaveResult("DOC-CLOSED", null, false, false));
            string traceId = Guid.NewGuid().ToString("N");
            return Task.Run(() => Save(path, request, cancellation, traceId));
        }
    }
    public Task<ReadResult> ReadAsync(string path, CancellationToken cancellation = default)
    {
        lock (lifecycle)
        {
            if (disposed) return Task.FromException<ReadResult>(new ContractError("DOC-CLOSED"));
            string traceId = Guid.NewGuid().ToString("N");
            return Task.Run(() => Read(path, cancellation, traceId));
        }
    }
    public Task<ClearResult> ClearUnfinishedSaveAsync(string path, CancellationToken cancellation = default)
    {
        lock (lifecycle)
        {
            if (disposed) return Task.FromResult(new ClearResult(ClearOutcome.Failed, "DOC-CLOSED", 0));
            string traceId = Guid.NewGuid().ToString("N");
            return Task.Run(() => Clear(path, cancellation, traceId));
        }
    }
    private ClearResult Clear(string path, CancellationToken cancellation, string traceId)
    {
        if (OperatingSystem.IsWindows()) return new WindowsProjectStore(hooks, Emit).Clear(path, cancellation, traceId);
        return new ClearResult(ClearOutcome.Failed, "DOC-UNSUPPORTED-PLATFORM", 0); // the store is Windows-only (Ruling 310 D1)
    }
    private ReadResult Read(string path, CancellationToken cancellation, string traceId)
    {
        if (OperatingSystem.IsWindows()) return new WindowsProjectStore(hooks, Emit).Read(path, cancellation, traceId);
        throw new ContractError("DOC-UNSUPPORTED-PLATFORM");
    }
    private void Emit(string action, string code, double elapsed, int? input, int? output, string traceId, bool? published, bool? durable)
    {
        try { telemetry.RecordPersistence(action, code, elapsed, input, output, traceId, published, durable); }
        catch (Exception) { /* Instrumentation failure cannot change a known I/O outcome; measurement is absent. */ }
    }

    private SaveResult Save(string path, SaveRequest request, CancellationToken cancellation, string traceId)
    {
        if (OperatingSystem.IsWindows()) return new WindowsProjectStore(hooks, Emit).Save(path, request, cancellation, traceId);
        return new SaveResult("DOC-UNSUPPORTED-PLATFORM", null, false, false);
    }

    /// <summary>Claim-scoped create-only publication for an immutable, hash-named library entry.</summary>
    public SaveResult PublishUnderClaim(string dir, string fileName, byte[] bytes, Func<bool> precondition)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        ArgumentNullException.ThrowIfNull(precondition);
        if (OperatingSystem.IsWindows()) return new WindowsProjectStore(hooks, Emit, IsClosed).PublishUnderClaim(dir, fileName, bytes, precondition);
        return new SaveResult("DOC-UNSUPPORTED-PLATFORM", null, false, false);
    }

    internal static string TempName(string operation) => ".cfd-" + Guid.Parse(operation).ToString("D") + ".tmp";
    internal static string BackupTempName(string operation) => ".cfd-" + Guid.Parse(operation).ToString("D") + ".bak.tmp";
    /// <summary>The rollback copy beside a project that first gains an Analysis run (ADR-0011 §6).</summary>
    public static string BackupName(string projectName) => projectName + ".v1.bak";

    // simplify: serialize cooperative overwrites in the selected directory. This prevents case/Unicode
    // aliases bypassing a raw-name lock. Upgrade only with measured per-file identity-lock lifetimes.
    internal static string ClaimName() => ".cfd-writer.claim";
    private bool IsClosed() { lock (lifecycle) return disposed; }
    /// <summary>The platform admission used by the store, before any per-path safety checks.</summary>
    public static bool PlatformAdmitted() => OperatingSystem.IsWindows() && WindowsProjectStore.PlatformAdmitted();

    private static readonly Regex ReservedDevice = new(@"\A(CON|PRN|AUX|NUL|COM[0-9¹²³]|LPT[0-9¹²³])(\..*)?\z",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>The store's path-component rule (design section 4): 1-255 chars, not . or .., no trailing dot/space, no forbidden/control chars, no DOS device names.</summary>
    public static bool IsValidPathComponent(string name) =>
        name.Length is >= 1 and <= 255 && name is not "." and not ".." && name[^1] is not ('.' or ' ') &&
        name.IndexOfAny(['\\', '/', ':', '*', '?', '"', '<', '>', '|', '\0']) < 0 && name.All(c => c >= ' ') && !ReservedDevice.IsMatch(name);

    internal static void Supported(bool? admission = null) => Require(admission ?? PlatformAdmitted(), "DOC-UNSUPPORTED-PLATFORM");
    private static void Require(bool condition, string code) { if (!condition) throw new ContractError(code); }
}

internal enum StoreStage { ParentOpened, ClaimCreated, TempCreated, Writing, FileFlushed, BeforePublish, Published, BeforeDirectoryFlush, ClearHeld, ClearTempsDisposed,
    /// <summary>Read-only Open (design 2.6): the attribute handle passed admission (O3), the data handle exists (O4), the read is about to start (O5).</summary>
    AttributeHandleOpened, DataHandleOpened, Reading,
    /// <summary>The Open walk applied the placeholder exception (design 2.6 O1, I-12): visited by no other walk.</summary>
    PlaceholderExceptionApplied }
internal sealed class StoreHooks
{
    internal bool? PlatformAdmission { get; init; }
    internal string? VolumeFileSystem { get; init; }
    /// <summary>
    /// Test seam for the Open path (design 2.6): the attributes and reparse tag the store reads at a <c>site</c> (<c>ancestor</c>, <c>attribute</c>,
    /// <c>data</c>, <c>attribute-after</c>, <c>data-after</c>) for the entry <c>name</c>, replaced by the returned pair. Null: the real values.
    /// </summary>
    internal Func<string, string, (uint Attributes, uint Tag), (uint Attributes, uint Tag)>? AttributeOverride { get; init; }
    internal Action<StoreStage>? OnStage { get; init; }
    internal int? WriteFragment { get; init; }
    internal int? FailWriteAfter { get; init; }
    internal int? PublicationError { get; init; }
    internal uint? CreationMode { get; init; }
    internal void Visit(StoreStage stage) => OnStage?.Invoke(stage);
}
