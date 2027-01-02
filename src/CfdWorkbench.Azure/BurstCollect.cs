using System.Globalization;
using System.Security.Cryptography;
using CfdWorkbench.Analysis.CfdRun;
using CfdWorkbench.Core;
using CfdWorkbench.Core.CfdRun;

namespace CfdWorkbench.Azure;

/// <summary>How the open project is written and read back. The app and the console give their own way; the read is of the disk, never of the session.</summary>
public interface IBurstProject
{
    AuthoringSession Session { get; }

    Task SaveAsync(CancellationToken ct);

    /// <summary>The bytes of the project file on the disk now, or null when there is none.</summary>
    Task<byte[]?> ReadSavedAsync(CancellationToken ct);
}

/// <summary>What is true in Azure after a run, each as it was read. A thing that could not be read is false.</summary>
public sealed record BurstTeardown(bool JobGone, bool FilesGone, bool NoComputerOn)
{
    public bool Complete => this is { JobGone: true, FilesGone: true, NoComputerOn: true };
}

/// <param name="State">What the fetch found. The other two are null when the run goes on or has no result.</param>
public sealed record Collected(FetchState State, CfdRunRecord? Run, BurstTeardown? Teardown);

/// <summary>
/// Takes one run from Azure into the project, once. The truth is the row in the saved project: files in Azure are deleted only after that row was read
/// back from the disk. Each call goes on where the last one stopped, so a stop anywhere loses nothing and doubles nothing. Its caller holds the store.
/// </summary>
public sealed class BurstCollect(BurstClient client, TimeProvider clock)
{
    /// <summary>Called after each step that a later start must be able to follow; a check stops the program there.</summary>
    internal Action<string>? Step { get; set; }

    /// <summary>What gives the pipeline the returned files; a check with a mesh of its own replaces it.</summary>
    public Func<string, ReturnedList, string, CfdExecution, AzureRunSubstrate> Substrate { get; init; } = (result, list, run, execution) => new AzureRunSubstrate(result, list, run, execution);

    /// <summary>What the row says of its start, and whether the one watched winglet of Ruling 459 is taken in. The tool of the campaign sets them.</summary>
    public CfdRunStartNote? StartNote { get; init; }
    public bool TakesHeldWinglet { get; init; }

    public async Task<Collected> CollectAsync(AzurePlacesStore store, Guid runId, IBurstProject project, string runsRoot, CancellationToken ct = default)
    {
        string jobId = BurstPlan.JobIdOf(runId), id = runId.ToString("D"), staging = Path.Combine(runsRoot, ".azure"), runFolder = Path.Combine(staging, jobId, "run");
        BurstJournalEntry Entry() => store.Places.Journal.SingleOrDefault(e => e.RunId == runId) ?? throw new ContractError(AzureCodes.RequestInvalid, "This computer knows no run on Azure with this id.");
        void Mark(BurstState to) { store.Save(store.Places.Move(runId, to, clock.GetUtcNow())); Step?.Invoke("marked " + to); }

        var row = await SavedRowAsync(project, Entry(), id, ct).ConfigureAwait(false);
        if (row is null)
        {
            if (Entry().State == BurstState.Saved) throw NotSaved();   // the file on the disk is another one now: nothing in Azure is touched
            var fetched = await new BurstFetch(client, clock).FetchAsync(store, runId, staging, ct).ConfigureAwait(false);
            if (fetched.State != FetchState.Ready) return new Collected(fetched.State, null, null);
            Step?.Invoke("fetched");
            if (project.Session.ReadCfdLedger().Runs.All(r => r.Run.RunId != id))
            {
                var model = ModelOf(project.Session, Entry(), fetched);
                var substrate = Substrate(fetched.Folder, fetched.List!, runFolder, new CfdExecution("burst-setup", "azure",
                    store.Places.Setup?.VmSize ?? throw new ContractError(AzureCodes.SetupMissing, "Azure is not set up for this any more, so the kind of the computer is not known."),
                    fetched.List!.Processor, fetched.List.BundleSha256, "linux-x64"));
                await new CfdCasePipelineService(project.Session, substrate, clock) { SolvesHeldWinglet = TakesHeldWinglet }.ExecuteAsync(model, BackendCapability.OpenFoamEsiV2512, startNote: StartNote, ct: ct, runId: id).ConfigureAwait(false);
                Step?.Invoke("recorded");
            }
            if (Entry().State == BurstState.Finished) Mark(BurstState.Collected);
            await project.SaveAsync(ct).ConfigureAwait(false);
            Step?.Invoke("saved");
            row = await SavedRowAsync(project, Entry(), id, ct).ConfigureAwait(false) ?? throw NotSaved();
        }
        if (Entry().State == BurstState.Submitted) Mark(BurstState.Finished);
        if (Entry().State == BurstState.Finished) Mark(BurstState.Collected);
        if (Entry().State == BurstState.Collected) Mark(BurstState.Saved);

        KeepCase(Path.Combine(staging, jobId), runFolder, runsRoot);
        Step?.Invoke("kept");
        var teardown = await TearDownAsync(store.Places.Setup, jobId, ct).ConfigureAwait(false);
        if (teardown.Complete) store.Save(store.Places.Clean(runId));
        return new Collected(FetchState.Ready, row, teardown);
    }

    /// <summary>
    /// Deletes the files and the job of a run by their exact names, then reads what is left. It creates nothing and ends a charge, so it needs no consent.
    /// </summary>
    public async Task<BurstTeardown> TearDownAsync(BurstSetup? setup, string jobId, CancellationToken ct = default)
    {
        bool files = false, job = false, off = false;
        try
        {
            await client.DeleteFilesAsync(jobId, ct).ConfigureAwait(false);
            Step?.Invoke("files deleted");
            files = await client.HasNoFilesAsync(jobId, ct).ConfigureAwait(false);
            await client.DeleteJobAsync(jobId, ct).ConfigureAwait(false);
            Step?.Invoke("job deleted");
            job = await client.FindJobAsync(jobId, ct).ConfigureAwait(false) is null;
            off = setup is not null && await client.HasNoComputerAsync(setup, ct).ConfigureAwait(false);
        }
        catch (ContractError e) when (e.Code is AzureCodes.NoAnswer or AzureCodes.Unexpected or AzureCodes.Rights) { }   // what was not read is not said to be gone
        return new BurstTeardown(job, files, off);
    }

    /// <summary>The row of this run in the project file on the disk: whole, and in the project that sent it.</summary>
    private static async Task<CfdRunRecord?> SavedRowAsync(IBurstProject project, BurstJournalEntry entry, string id, CancellationToken ct)
    {
        if (await project.ReadSavedAsync(ct).ConfigureAwait(false) is not { } bytes) return null;
        var saved = NativeProject.Read(bytes);
        if (!string.Equals(saved.ProjectId, entry.ProjectId.ToString("D"), StringComparison.Ordinal))
            throw new ContractError(AzureCodes.RequestInvalid, "This run belongs to another project. Open the project that sent it, then collect. Its result is kept.");
        return saved.Cfd?.Runs.FirstOrDefault(r => r.RunId == id && CfdRunRecords.VerifyRun(r));
    }

    /// <summary>The case that was sent, built again from the open design. A design that was changed since does not give it: then the text names the way back, and until when the result stays.</summary>
    private static TypedCaseModel ModelOf(AuthoringSession session, BurstJournalEntry entry, Fetched fetched)
    {
        TypedCaseModel? model = null;
        try { model = CfdCaseRun.Model(session, entry.Kind == BurstCaseKind.Wing ? CfdCaseKind.Wing : CfdCaseKind.Section, entry.Op, entry.Water, settings: entry.Settings); }
        catch (ContractError) { }
        if (model?.ComputeCaseKey() == entry.RunKey) return model;
        string revision = "the revision that it was sent from";
        try { revision = "revision " + session.RevisionOf(entry.AcceptedId).Ordinal.ToString(CultureInfo.InvariantCulture); } catch (ContractError) { }
        throw new ContractError(AzureCodes.DesignChanged, string.Create(CultureInfo.InvariantCulture,
            $"The design was changed since this run was sent. Go back to {revision}, then collect; after that you can return to your changes. The result is not lost: it is on this computer now, and in Azure until {fetched.KeptUntil:yyyy-MM-dd}."));
    }

    /// <summary>The case folder goes to the runs of this computer, under the name of a local run, so that the same rule trims it. The downloads are not needed any more.</summary>
    private void KeepCase(string jobFolder, string runFolder, string runsRoot)
    {
        if (Directory.Exists(runFolder))
            Directory.Move(runFolder, Path.Combine(runsRoot, clock.GetUtcNow().UtcDateTime.ToString("yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture) + "-" + Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(4))));
        if (Directory.Exists(jobFolder)) Directory.Delete(jobFolder, recursive: true);
    }

    private static ContractError NotSaved() => new(AzureCodes.NotSaved, "The project file on the disk does not hold this run, so nothing in Azure was deleted. Save the project, then collect again.");
}
