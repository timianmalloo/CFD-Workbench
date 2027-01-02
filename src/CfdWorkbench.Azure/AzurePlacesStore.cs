using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using CfdWorkbench.Core;

namespace CfdWorkbench.Azure;

/// <summary>
/// The file <c>azure-places.dat</c>, encrypted for the Windows account, and the lock file beside it. Who changes it holds the lock from the read to
/// the end of the work, so an entry of a job that bills is never lost to a second program (as <c>CfdStartGate</c> does for a runs folder).
/// It is written whole to a second file that then takes the place of the first: a stop between the two leaves the old one whole.
/// </summary>
public sealed class AzurePlacesStore : IDisposable
{
    public const string FileName = "azure-places.dat", LockName = "azure-places.lock";

    private static readonly TimeSpan Pause = TimeSpan.FromMilliseconds(100);
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectRequiredConstructorParameters = true,
        RespectNullableAnnotations = true,
        Converters = { new JsonStringEnumConverter(allowIntegerValues: false) }
    };

    private readonly string folder;
    private readonly FileStream held;

    private AzurePlacesStore(string folder, FileStream held, AzurePlaces places) => (this.folder, this.held, Places) = (folder, held, places);

    /// <summary>The content as this holder last read or wrote it.</summary>
    public AzurePlaces Places { get; private set; }

    /// <summary>Called on each side of each step of a write; a check stops the program there.</summary>
    internal Action<string>? Step { get; set; }

    /// <summary>The held store, or a refusal when another program holds it for longer than <paramref name="wait"/> (5 s when it is not given).</summary>
    public static Task<AzurePlacesStore> EnterAsync(string folder, TimeSpan? wait = null, CancellationToken ct = default)
    {
        Directory.CreateDirectory(folder);
        return TakeAsync();

        async Task<AzurePlacesStore> TakeAsync()
        {
            var watch = Stopwatch.StartNew();
            while (true)
            {
                FileStream held;
                try { held = new FileStream(Path.Combine(folder, LockName), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1); }
                catch (IOException)
                {
                    if (watch.Elapsed >= (wait ?? TimeSpan.FromSeconds(5)))
                        throw new ContractError(AzureCodes.StoreBusy, "Another window or program works with the Azure run now. Nothing was started. Try again when it is done.");
                    await Task.Delay(Pause, ct).ConfigureAwait(false);
                    continue;
                }
                // Read after the lock, never before it.
                try { return new AzurePlacesStore(folder, held, Read(folder)); }
                catch { held.Dispose(); throw; }
            }
        }
    }

    /// <summary>
    /// The content now, with no lock taken. A file that is not there is an empty store. A file that cannot be read is never one: the caller starts
    /// nothing in Azure, because a job that bills may stand in it.
    /// </summary>
    public static AzurePlaces Read(string folder)
    {
        byte[]? bytes = Retry(() =>
        {
            try
            {
                using var file = new FileStream(Path.Combine(folder, FileName), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                byte[] all = new byte[file.Length];
                file.ReadExactly(all);
                return all;
            }
            catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException) { return null; }
        }, _ => Unreadable());
        if (bytes is null) return AzurePlaces.Empty;
        if (AccountProtection.Unprotect(bytes) is not { } clear) throw Unreadable();
        try
        {
            return JsonSerializer.Deserialize<AzurePlaces>(clear, Json) is { SchemaVersion: AzurePlaces.CurrentSchema } places ? places : throw Unreadable();
        }
        catch (JsonException) { throw Unreadable(); }
        finally { CryptographicOperations.ZeroMemory(clear); }
    }

    private static ContractError Unreadable() =>
        new(AzureCodes.StoreUnreadable,
            "The list of Azure runs on this computer cannot be read, so nothing was started. A run in it may still cost money: look for jobs in the Azure portal.");

    /// <summary>Writes the content and flushes it to the disk. After it returns, the content is the one that a later start reads.</summary>
    public void Save(AzurePlaces places)
    {
        string path = Path.Combine(folder, FileName), next = path + ".new";
        byte[] clear = JsonSerializer.SerializeToUtf8Bytes(places, Json);
        byte[] bytes;
        try { bytes = AccountProtection.Protect(clear); }
        finally { CryptographicOperations.ZeroMemory(clear); }
        using (var file = new FileStream(next, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            Step?.Invoke("open");
            file.Write(bytes);
            Step?.Invoke("written");
            file.Flush(flushToDisk: true);
        }
        Step?.Invoke("flushed");
        Retry(() => { File.Move(next, path, overwrite: true); return true; }, e => e);
        Places = places;
        Step?.Invoke("replaced");
    }

    /// <summary>A virus scanner or a reader can keep the file for a moment, so a refusal is tried again for a second.</summary>
    private static T Retry<T>(Func<T> act, Func<Exception, Exception> give)
    {
        for (int i = 1; ; i++)
        {
            try { return act(); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                if (i == 10) throw give(e);
                Thread.Sleep(Pause);
            }
        }
    }

    public void Dispose() => held.Dispose();
}
