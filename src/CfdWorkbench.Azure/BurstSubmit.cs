using CfdWorkbench.Core;

namespace CfdWorkbench.Azure;

/// <summary>Sends one run, and finds out after a stop what became of it. Its caller holds the store for the whole call.</summary>
public sealed class BurstSubmit(BurstClient client, TimeProvider clock)
{
    private const int Rounds = 3;

    /// <summary>
    /// Sends the case and the job of one consent. The journal is on the disk before each request that it explains, so a stop at any point leaves an
    /// entry that <see cref="RecoverAsync"/> can settle.
    /// </summary>
    public async Task<BurstJournalEntry> SendAsync(AzurePlacesStore store, BurstPlan plan, BurstPrice price, SpendConsent consent, BurstUpload upload, CancellationToken ct = default)
    {
        BurstLimits.Check(plan, price);
        if (clock.GetUtcNow() - price.ReadAt is var age && (age > BurstLimits.PriceLife || age < TimeSpan.Zero))
            throw new ContractError(AzureCodes.RequestInvalid, "The price was read more than a day ago. Look at the cost again. Nothing was sent.");
        var setup = store.Places.Setup is { RemovalConfirmedUtc: null } made ? made : throw new ContractError(AzureCodes.SetupMissing, "Azure is not set up for this yet. Nothing was sent.");
        string? differs = plan.SubscriptionId != setup.SubscriptionId ? "subscription" : plan.Region != setup.Region ? "region"
            : plan.VmSize != setup.VmSize ? "computer type" : plan.SpendLimit != setup.SpendLimit ? "spend limit" : null;
        if (differs is not null) throw new ContractError(AzureCodes.RequestInvalid, "A setting is not the one of your setup: " + differs + ". Nothing was sent.");
        var deadline = clock.GetUtcNow() + plan.TimeLimit - BurstLimits.UploadReserve;
        var begun = store.Places.Begin(new BurstJournalEntry(plan.RunId, plan.RunKey, plan.ProjectId, plan.AcceptedId, plan.Kind, plan.Op, plan.Water, plan.Region,
            (int)plan.TimeLimit.TotalMinutes, deadline, plan.SpendLimit, price.HourlyRate, price.ReadAt, BurstLimits.HighestCost(plan, price), BurstState.Prepared, clock.GetUtcNow()));
        await client.CheckQuotaAsync(setup, ct).ConfigureAwait(false);
        var permit = consent.Use(plan, price);
        store.Save(begun);
        try
        {
            foreach (var file in upload.Files) await client.PutCaseFileAsync(permit, file.Name, file.Bytes, ct).ConfigureAwait(false);
            await client.PutCaseFileAsync(permit, BurstJob.RequestFile, BurstJob.Request(plan, deadline, upload), ct).ConfigureAwait(false);
        }
        catch (ContractError) { Move(BurstState.NotStarted); throw; }
        Move(BurstState.Uploaded);
        Move(BurstState.Submitting);
        for (int round = 1; round <= Rounds; round++)
        {
            JobAnswer answer;
            try { answer = await client.CreateJobAsync(permit, setup, plan, ct).ConfigureAwait(false); }
            catch (ContractError) { Move(BurstState.NotStarted); throw; }   // a plain refusal: there is no job
            if (answer == JobAnswer.NoAnswer)
            {
                await client.PauseAsync(round, ct).ConfigureAwait(false);
                // With no answer to this look either, the entry stays as it is: the next start looks again.
                if (await client.FindJobAsync(plan.JobId, ct).ConfigureAwait(false) is null) continue;
            }
            return Move(BurstState.Submitted);
        }
        Move(BurstState.NotStarted);
        throw new ContractError(AzureCodes.NoAnswer, "Azure did not answer, and there is no job of this run. Nothing was started. Try again later.");

        BurstJournalEntry Move(BurstState to)
        {
            store.Save(store.Places.Move(plan.RunId, to, clock.GetUtcNow()));
            return store.Places.Journal.Single(e => e.RunId == plan.RunId);
        }
    }

    /// <summary>
    /// At a start of the app, when signed in: settles each entry that a stop left open, and lists each job of ours that no entry explains as left over.
    /// It reads only. A run that was never sent is looked for again each time, because a late answer cannot be ruled out.
    /// </summary>
    public async Task RecoverAsync(AzurePlacesStore store, CancellationToken ct = default)
    {
        var jobs = await client.ListJobsAsync(ct).ConfigureAwait(false);
        var places = store.Places;
        foreach (var entry in places.Journal)
        {
            bool found = jobs.Contains(BurstPlan.JobIdOf(entry.RunId), StringComparer.Ordinal);
            BurstState? to = entry.State switch
            {
                BurstState.Prepared or BurstState.Uploaded => BurstState.NotStarted,   // the request for the job comes after the next state
                BurstState.Submitting => found ? BurstState.Submitted : BurstState.NotStarted,
                BurstState.NotStarted when found => BurstState.Submitted,
                _ => null
            };
            if (to is { } next) places = places.Move(entry.RunId, next, clock.GetUtcNow());
        }
        var ours = places.Journal.Select(e => BurstPlan.JobIdOf(e.RunId)).ToHashSet(StringComparer.Ordinal);
        places = places with
        {
            LeftOver = [.. jobs.Where(j => !ours.Contains(j)).Select(j => places.LeftOver.FirstOrDefault(l => l.ResourceId == j) ?? new AzureLeftOver(j, clock.GetUtcNow()))]
        };
        store.Save(places);
    }
}
