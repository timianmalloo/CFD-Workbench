using CfdWorkbench.Core;
using CfdWorkbench.Core.CfdRun;

namespace CfdWorkbench.Azure;

/// <summary>
/// Where a burst run stands. Each state is on the disk before the request that follows it. <see cref="Collected"/> and <see cref="Saved"/> are
/// marks that can be made again: the truth is the row in the saved project.
/// </summary>
public enum BurstState
{
    Prepared, Uploaded, Submitting, Submitted, Finished, Collected, Saved,
    /// <summary>No job was made. It is looked for once more at each start, because a late answer cannot be ruled out.</summary>
    NotStarted,
    Stopped,
    /// <summary>The task ended, the list of its files was read, and the result is not in it.</summary>
    NoResult
}

/// <summary>One burst setup, by the names that its resources have in Azure. <paramref name="RemovalConfirmedUtc"/> is when a read answered 404.</summary>
public sealed record BurstSetup(Guid TenantId, Guid SubscriptionId, string Region, string ResourceGroup, string BatchAccount, string StorageAccount,
    string PoolId, string VmSize, string VmFamily, int Cores, decimal SpendLimit, DateTimeOffset CreatedUtc, DateTimeOffset? RemovalConfirmedUtc);

/// <summary>One job sent to Azure, which is one point. It holds what is needed to build the same case again from the saved project.</summary>
public sealed record BurstJournalEntry(Guid RunId, string RunKey, Guid ProjectId, string AcceptedId, BurstCaseKind Kind, OperatingPoint Op, WaterRecord Water,
    string Region, int TimeLimitMinutes, DateTimeOffset DeadlineUtc, decimal SpendLimit, decimal HourlyRate, DateTimeOffset PriceReadAt, decimal HighestCost,
    BurstState State, DateTimeOffset StateAtUtc, CfdRunSettings? Settings = null)
{
    /// <summary>A run that may still cost money or still has a result to fetch. While one lives, no other is sent.</summary>
    public bool Lives => State is not (BurstState.NotStarted or BurstState.Stopped or BurstState.NoResult);
}

/// <summary>A thing in Azure that is not confirmed gone and that no entry of the journal explains.</summary>
public sealed record AzureLeftOver(string ResourceId, DateTimeOffset FoundUtc);

/// <summary>
/// The content of the one store of names that lead to a place in Azure (spec, A13). A cleaned run has no entry any more.
/// </summary>
public sealed record AzurePlaces(int SchemaVersion, BurstSetup? Setup, IReadOnlyList<BurstJournalEntry> Journal, IReadOnlyList<AzureLeftOver> LeftOver)
{
    public const int CurrentSchema = 1;

    public static AzurePlaces Empty { get; } = new(CurrentSchema, null, [], []);

    /// <summary>With a new entry, or a refusal while another run lives.</summary>
    public AzurePlaces Begin(BurstJournalEntry entry)
    {
        if (Journal.Any(e => e.RunId == entry.RunId)) throw new InvalidOperationException("The run is in the journal already.");
        if (Journal.Any(e => e.Lives))
            throw new ContractError(AzureCodes.RunLives, "A run on Azure has not ended here yet, so no other was sent. Collect it, stop it, or clean it first.");
        return this with { Journal = [.. Journal, entry] };
    }

    /// <summary>With the entry in its next state. A move that the order does not allow is a fault of the program and throws.</summary>
    public AzurePlaces Move(Guid runId, BurstState to, DateTimeOffset at)
    {
        var entry = Find(runId);
        bool next = (entry.State, to) switch
        {
            (BurstState.Prepared, BurstState.Uploaded) or (BurstState.Uploaded, BurstState.Submitting) or (BurstState.Submitting, BurstState.Submitted) => true,
            (BurstState.Submitted, BurstState.Finished) or (BurstState.Finished, BurstState.Collected) or (BurstState.Collected, BurstState.Saved) => true,
            (BurstState.Prepared or BurstState.Uploaded or BurstState.Submitting, BurstState.NotStarted) => true,
            (BurstState.NotStarted, BurstState.Submitted) => true,   // the job was found after all
            (BurstState.Submitted, BurstState.Stopped) or (BurstState.Finished, BurstState.NoResult) => true,
            _ => false
        };
        if (!next) throw new InvalidOperationException($"A burst run does not go from {entry.State} to {to}.");
        return this with { Journal = [.. Journal.Select(e => e.RunId == runId ? e with { State = to, StateAtUtc = at } : e)] };
    }

    /// <summary>
    /// Without the entry: its files in Azure are gone, or the person gave them up. It ends a refused result too, so the next run is not blocked. A run
    /// whose job may still go on keeps its entry: nothing else on this computer says that it bills.
    /// </summary>
    public AzurePlaces Clean(Guid runId)
    {
        if (Find(runId).State is BurstState.Prepared or BurstState.Uploaded or BurstState.Submitting or BurstState.Submitted)
            throw new ContractError(AzureCodes.RunLives, "This run may still go on in Azure, so its entry stays. Stop it first.");
        return this with { Journal = [.. Journal.Where(e => e.RunId != runId)] };
    }

    private BurstJournalEntry Find(Guid runId) =>
        Journal.SingleOrDefault(e => e.RunId == runId) ?? throw new InvalidOperationException("The run is not in the journal.");
}
