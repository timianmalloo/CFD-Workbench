using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using CfdWorkbench.Core;

namespace CfdWorkbench.Azure;

/// <summary>One file as the node says it wrote it: the compressed file and the size of what is in it.</summary>
public sealed record ReturnedFile(string Name, long Bytes, string Sha256, long UnpackedBytes);

/// <summary>One step as the node measured it. Null in the list: the node did not come to it.</summary>
/// <param name="Reason">Why the step failed, when the step itself said so: words for a person, plain letters alone. They prove nothing, as the rest of the list.</param>
public sealed record ReturnedStep(int ExitCode, double Seconds, bool TimedOut, long? PeakRssBytes, string? Reason = null)
{
    public const int LongestReason = 600;

    /// <summary>A reason as the list takes it: plain letters, and not without an end. Null stays null.</summary>
    internal static string? Plain(string? reason)
    {
        if (string.IsNullOrWhiteSpace(reason)) return null;
        string plain = string.Concat(reason.Select(c => c is >= ' ' and <= '~' ? c : ' ')).Trim();
        return plain.Length <= LongestReason ? plain : plain[..LongestReason].TrimEnd();
    }
}

/// <summary>
/// The node's own list, <c>result.json</c>. It proves transport and nothing else: a node that lies writes a list that fits. The verdict of the run
/// comes from the files, by the code that judges a local run. <paramref name="PolyMeshHash"/> is taken over the five mesh files alone, after the mesh and
/// before checkMesh: checkMesh writes sets of cells beside them, which are no part of the mesh and do not come back.
/// <paramref name="NewerPackages"/> are the packages that the image held in a newer version than the bundle: name, version of the bundle, version there.
/// </summary>
public sealed record ReturnedList(int SchemaVersion, Guid RunId, string RunKey, string BundleSha256, string PolyMeshHash, int Ranks, int Attempts,
    int FinalTime, string? Processor, ReturnedStep? Mesh, ReturnedStep? Solve, IReadOnlyList<ReturnedFile> Files, IReadOnlyList<string>? NewerPackages = null);

public enum FetchState { StillRuns, Ready, NoResult }

/// <param name="KeptUntil">When the storage rule deletes the files in Azure.</param>
public sealed record Fetched(FetchState State, string Folder, ReturnedList? List, DateTimeOffset KeptUntil = default);

/// <summary>A blob in the list of a container.</summary>
internal sealed record BlobEntry(string Name, long Bytes, DateTimeOffset? LastModified);

/// <summary>
/// Brings the results of one run into a staging folder. A file that is there with the right hash is never asked for again; a file that is cut or wrong
/// is no loss, because the one in Azure stays. Only a read list of Azure that lacks the result ends a run as lost. Its caller holds the store.
/// </summary>
public sealed partial class BurstFetch(BurstClient client, TimeProvider clock)
{
    /// <summary>Provisional (Ruling 434). Above it nothing in Azure is deleted.</summary>
    public const long LargestResult = 512L << 20, LargestUnpacked = 2L << 30;

    /// <summary>The storage rule deletes a file this long after its last write.</summary>
    public static readonly TimeSpan KeptInAzure = TimeSpan.FromDays(7);

    /// <summary>Called before a downloaded file gets its name (<c>checked</c>) and after it (<c>named</c>); a check stops the program there.</summary>
    internal Action<string>? Step { get; set; }

    public async Task<Fetched> FetchAsync(AzurePlacesStore store, Guid runId, string stagingRoot, CancellationToken ct = default)
    {
        string jobId = BurstPlan.JobIdOf(runId), folder = Path.Combine(stagingRoot, jobId);
        var entry = store.Places.Journal.SingleOrDefault(e => e.RunId == runId) ?? throw new ContractError(AzureCodes.RequestInvalid, "This computer knows no run on Azure with this id.");
        if (entry.State == BurstState.Submitted)
        {
            // A job that is gone has ended too: its files say what became of it.
            if (await client.FindJobAsync(jobId, ct).ConfigureAwait(false) is { } state and not "completed") return new Fetched(FetchState.StillRuns, folder, null);
            store.Save(store.Places.Move(runId, BurstState.Finished, clock.GetUtcNow()));
        }
        else if (entry.State is not (BurstState.Finished or BurstState.Collected)) throw new ContractError(AzureCodes.RequestInvalid, "This run has no result to fetch: it is " + entry.State + ".");

        var there = await client.ListFilesAsync(BurstJob.OutContainer, jobId, ct).ConfigureAwait(false);
        if (there.FirstOrDefault(b => b.Name == ListName) is not { } listed)
        {
            if (entry.State == BurstState.Collected) throw new ContractError(AzureCodes.ResultMissing, "The result is no longer in Azure, and the project does not hold it.");
            store.Save(store.Places.Move(runId, BurstState.NoResult, clock.GetUtcNow()));
            return new Fetched(FetchState.NoResult, folder, null);
        }
        if (listed.Bytes is < 1 or > LargestList) throw Unsafe();
        Directory.CreateDirectory(folder);
        var list = await ReadListAsync(jobId, folder, listed, entry, ct).ConfigureAwait(false);
        foreach (var file in list.Files)
        {
            var blob = there.FirstOrDefault(b => b.Name == file.Name)
                ?? throw new ContractError(AzureCodes.ResultMissing, "The result is not whole: Azure lacks a file that the run wrote. What is there stays in Azure. Run the point again, and clean this one.");
            if (blob.Bytes != file.Bytes) throw Unsafe();
        }
        var keptUntil = (there.Min(b => b.LastModified) ?? entry.StateAtUtc) + KeptInAzure;
        if (list.Files.Sum(f => f.Bytes) + listed.Bytes > LargestResult || list.Files.Sum(f => f.UnpackedBytes) > LargestUnpacked)
            throw new ContractError(AzureCodes.ResultTooLarge, string.Create(CultureInfo.InvariantCulture,
                $"The result is larger than this version takes, so nothing was fetched. Its files stay in Azure until {keptUntil:yyyy-MM-dd} and bill as storage until then; the amount is Not recorded. To remove them now, clean this run."));
        foreach (var file in list.Files)
        {
            string path = Path.Combine(folder, file.Name);
            if (await HashOfAsync(path, ct).ConfigureAwait(false) == file.Sha256) continue;
            await TakeAsync(jobId, path, file.Name, file.Bytes, file.Sha256, ct).ConfigureAwait(false);
        }
        return new Fetched(FetchState.Ready, folder, list, keptUntil);
    }

    private const string ListName = "result.json";
    private const long LargestList = 1 << 16;

    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        UnmappedMemberHandling = System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow,
        RespectRequiredConstructorParameters = true,
        RespectNullableAnnotations = true
    };

    private static ContractError Unsafe() => new(AzureCodes.BundleUnsafe, "The list of result files is damaged or not safe, so nothing was fetched. The files stay in Azure.");

    /// <summary>Reads the node's list. It is read again each time: it is small, and nothing vouches for the copy here.</summary>
    private async Task<ReturnedList> ReadListAsync(string jobId, string folder, BlobEntry listed, BurstJournalEntry entry, CancellationToken ct)
    {
        string path = Path.Combine(folder, ListName);
        await TakeAsync(jobId, path, ListName, listed.Bytes, null, ct).ConfigureAwait(false);
        ReturnedList list;
        try
        {
            await using var file = Open(path);
            list = await JsonSerializer.DeserializeAsync<ReturnedList>(file, Json, ct).ConfigureAwait(false) ?? throw Unsafe();
        }
        catch (JsonException) { throw Unsafe(); }
        bool fits = list is { SchemaVersion: 1, Files.Count: > 0, Ranks: > 0 and <= 1024, Attempts: > 0 and <= 100, FinalTime: >= 0 and <= 100_000 }
            && Step(list.Mesh) && Step(list.Solve) && (list.Processor is null || Processor().IsMatch(list.Processor))
            && list.RunId == entry.RunId && list.RunKey == entry.RunKey && Hash().IsMatch(list.BundleSha256) && Hash().IsMatch(list.PolyMeshHash)
            && (list.NewerPackages is null || (list.NewerPackages.Count <= 100 && list.NewerPackages.All(p => Package().IsMatch(p))))
            && list.Files.All(f => f.Name != ListName && BurstJob.ResultFiles.Contains(f.Name, StringComparer.Ordinal) && Hash().IsMatch(f.Sha256)
                && f.Bytes is > 0 and <= long.MaxValue / 64 && f.UnpackedBytes is >= 0 and <= long.MaxValue / 64)
            && list.Files.Select(f => f.Name).Distinct(StringComparer.Ordinal).Count() == list.Files.Count;
        return fits ? list : throw Unsafe();

        static bool Step(ReturnedStep? step) => step is null or { Seconds: >= 0 and < 1e7, PeakRssBytes: null or >= 0 } && step?.Reason == ReturnedStep.Plain(step?.Reason);
    }

    /// <summary>One file: under another name first, to the disk, compared, and only then its own name.</summary>
    private async Task TakeAsync(string jobId, string path, string name, long bytes, string? sha256, CancellationToken ct)
    {
        string part = path + ".part";
        await using (var file = new FileStream(part, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            string? got = await client.GetResultFileAsync(jobId, name, file, bytes, ct).ConfigureAwait(false);
            if (got is null) throw new ContractError(AzureCodes.ResultMissing, "A result file is no longer in Azure. Files are deleted there 7 days after they were written.");
            if (file.Length != bytes || (sha256 is not null && got != sha256))
                throw new ContractError(AzureCodes.BundleHash, "A result file did not arrive as it was written, so it was not stored. The file in Azure stays. Collect again.");
            file.Flush(flushToDisk: true);
        }
        Step?.Invoke("checked");
        File.Move(part, path, overwrite: true);
        Step?.Invoke("named");
    }

    private static FileStream Open(string path) => new(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);

    private static async Task<string?> HashOfAsync(string path, CancellationToken ct)
    {
        if (!File.Exists(path)) return null;
        await using var file = Open(path);
        return Convert.ToHexStringLower(await SHA256.HashDataAsync(file, ct).ConfigureAwait(false));
    }

    [GeneratedRegex(@"\A[0-9a-f]{64}\z", RegexOptions.CultureInvariant)] private static partial Regex Hash();
    [GeneratedRegex(@"\A[A-Za-z0-9 ()@.,+-]{1,100}\z", RegexOptions.CultureInvariant)] private static partial Regex Processor();
    [GeneratedRegex(@"\A[a-z0-9.+-]{1,80} [A-Za-z0-9.:~+-]{1,80} [A-Za-z0-9.:~+-]{1,80}\z", RegexOptions.CultureInvariant)] private static partial Regex Package();
}
