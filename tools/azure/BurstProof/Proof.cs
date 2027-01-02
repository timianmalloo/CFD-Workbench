using System.Text.Json;
using CfdWorkbench.Analysis.CfdRun;
using CfdWorkbench.Azure;
using CfdWorkbench.Core;
using CfdWorkbench.Core.CfdRun;

namespace BurstProof;

/// <summary>What burst_run.py knows of the setup that it made, and the terms of the run. It stands in the folder of the run, which is outside every repository.</summary>
internal sealed record ProofTerms(Guid SubscriptionId, string Region, string ResourceGroup, string BatchAccount, string StorageAccount, string PoolId, string VmSize, string VmFamily, int Cores,
    int TimeLimitMinutes, decimal HourlyRate, decimal OtherCosts, decimal Limit);

/// <summary>The case of a proof run: the one of a local run that this project holds, so that the two results can be compared.</summary>
internal sealed record ProofCase(string RunKey, string Kind, string LocalRunId, double SpeedMs, double AngleDeg, int Files, long Bytes);

internal sealed record ProofSent(string JobId, Guid RunId, string RunKey, DateTimeOffset DeadlineUtc, decimal HighestCost);

/// <param name="Difference">Azure minus here; null when one side has no value.</param>
/// <param name="Band">Provisional, by nobody ruled (spec, A6).</param>
internal sealed record ProofValue(string Name, double? Here, double? Azure, double? Difference, double Band, bool? Inside);

internal sealed record ProofResult(string State, string? Reason, string? AzureState, string? HereState, double? AzureSolveMinutes, double? HereSolveMinutes, long? AzureCells, long? HereCells, IReadOnlyList<ProofValue> Values);

/// <summary>The two moments of a proof run at which the product works. In between the files travel, and none of that is here.</summary>
internal static class Proof
{
    internal const string ProjectFile = "project.cfdw", SendFolder = "send", BackFolder = "back";

    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, WriteIndented = true, UnmappedMemberHandling = System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow, RespectRequiredConstructorParameters = true };

    /// <summary>Builds the case and its upload, and writes nothing: what cannot be sent is refused here, before anything exists in Azure.</summary>
    internal static ProofCase Check(string projectPath, BurstCaseKind kind, string? localRunId)
    {
        using var session = Open(projectPath);
        var (local, model, upload) = CaseOf(session, kind, localRunId);
        return new ProofCase(model.ComputeCaseKey(), kind.ToString(), local.RunId, local.Op.Speed, local.Op.AlphaDeg, upload.Files.Count, upload.Files.Sum(f => (long)f.Bytes.Length));
    }

    /// <summary>
    /// Writes to <paramref name="folder"/> what goes to Azure (<c>send</c>), a copy of the project, and the journal of the run. The time limit runs from now,
    /// so this comes last before the files go.
    /// </summary>
    internal static async Task<ProofSent> PrepareAsync(string projectPath, BurstCaseKind kind, string? localRunId, string termsPath, string folder, TimeProvider clock)
    {
        var terms = JsonSerializer.Deserialize<ProofTerms>(File.ReadAllBytes(termsPath), Json) ?? throw new ContractError(AzureCodes.RequestInvalid, "The terms of the run cannot be read.");
        using var session = Open(projectPath);
        var (_, model, upload) = CaseOf(session, kind, localRunId);
        var now = clock.GetUtcNow();
        var setup = new BurstSetup(Guid.Empty, terms.SubscriptionId, terms.Region, terms.ResourceGroup, terms.BatchAccount, terms.StorageAccount, terms.PoolId, terms.VmSize, terms.VmFamily, terms.Cores, terms.Limit, now, null);
        var plan = new BurstPlan(Guid.NewGuid(), model.ComputeCaseKey(), Guid.Parse(NativeProject.Read(File.ReadAllBytes(projectPath)).ProjectId), model.Inputs.AcceptedId, session.RevisionOf(model.Inputs.AcceptedId).Ordinal, kind,
            "openfoam-esi", "v2512", terms.SubscriptionId, terms.Region, terms.VmSize, 1, TimeSpan.FromMinutes(terms.TimeLimitMinutes), terms.Limit, model.Op, model.Water);
        var price = new BurstPrice(terms.HourlyRate, terms.OtherCosts, false, now);
        BurstLimits.Check(plan, price);
        var deadline = now + plan.TimeLimit - BurstLimits.UploadReserve;
        decimal highest = BurstLimits.HighestCost(plan, price);

        string send = Path.Combine(folder, SendFolder), sentCase = Path.Combine(send, "case", plan.JobId);
        if (Directory.Exists(send)) throw new ContractError(AzureCodes.RequestInvalid, "This folder holds a run already. Give a new one.");
        foreach (var file in upload.Files.Append(new BurstFile(BurstJob.RequestFile, BurstJob.Request(plan, deadline, upload))))
        {
            string path = Path.Combine(sentCase, file.Name.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            await File.WriteAllBytesAsync(path, file.Bytes).ConfigureAwait(false);
        }
        await File.WriteAllBytesAsync(Path.Combine(send, "job.json"), BurstJob.Body(setup, plan)).ConfigureAwait(false);
        File.Copy(projectPath, Path.Combine(folder, ProjectFile));

        using var store = await AzurePlacesStore.EnterAsync(folder).ConfigureAwait(false);
        var places = (store.Places with { Setup = setup }).Begin(new BurstJournalEntry(plan.RunId, plan.RunKey, plan.ProjectId, plan.AcceptedId, plan.Kind, plan.Op, plan.Water, plan.Region,
            terms.TimeLimitMinutes, deadline, plan.SpendLimit, price.HourlyRate, price.ReadAt, highest, BurstState.Prepared, now));
        foreach (var state in new[] { BurstState.Uploaded, BurstState.Submitting, BurstState.Submitted }) places = places.Move(plan.RunId, state, now);
        store.Save(places);
        return new ProofSent(plan.JobId, plan.RunId, plan.RunKey, deadline, highest);
    }

    /// <summary>Takes the returned files through the product's own collect into the copy of the project, and sets the two runs side by side.</summary>
    internal static async Task<ProofResult> CollectAsync(string folder, Guid runId, string localRunId, TimeProvider clock, Func<string, ReturnedList, string, CfdExecution, AzureRunSubstrate>? substrate = null)
    {
        string path = Path.Combine(folder, ProjectFile);
        using var session = Open(path);
        using var store = await AzurePlacesStore.EnterAsync(folder).ConfigureAwait(false);
        var here = session.ReadCfdLedger().Runs.Single(r => r.Run.RunId == localRunId).Run;
        // A collect that ended well leaves no entry in the journal: its row stands in the project.
        if (store.Places.Journal.All(e => e.RunId != runId) && session.ReadCfdLedger().Runs.FirstOrDefault(r => r.Run.RunId == runId.ToString("D")) is { } done)
            return Compare(nameof(FetchState.Ready), done.Run, here);
        var azure = new FolderAzure(Path.Combine(folder, BackFolder));
        var collect = substrate is null ? new BurstCollect(new BurstClient(azure, azure, clock), clock) : new BurstCollect(new BurstClient(azure, azure, clock), clock) { Substrate = substrate };
        var got = await collect.CollectAsync(store, runId, new Project(session, path), Path.Combine(folder, "runs")).ConfigureAwait(false);
        var result = Compare(got.State.ToString(), got.Run, here);
        await File.WriteAllBytesAsync(Path.Combine(folder, "comparison.json"), JsonSerializer.SerializeToUtf8Bytes(result, Json)).ConfigureAwait(false);
        return result;
    }

    internal static ProofResult Compare(string state, CfdRunRecord? there, CfdRunRecord here)
    {
        ProofValue Value(string name, Func<CfdRunRecord, double?> of, double band, bool share = false)
        {
            double? a = of(here), b = there is null ? null : of(there), d = b - a;
            return new ProofValue(name, a, b, d, band, d is null ? null : Math.Abs(share ? d.Value / a!.Value : d.Value) <= band);
        }
        return new ProofResult(state, there?.Events[^1].Reason, there?.CurrentState.ToString(), here.CurrentState.ToString(), there?.Resources.WallMs / 6e4, here.Resources.WallMs / 6e4, there?.Resources.Cells, here.Resources.Cells,
        [
            Value("Cl", r => r.ResidualSummary?.ClWindowMean, 0.001),
            Value("Cd", r => r.ResidualSummary?.CdWindowMean, 0.0002),
            Value("y+ p95 (share)", r => r.MeshGate?.YPlusP95, 0.05, share: true)
        ]);
    }

    private static AuthoringSession Open(string projectPath)
    {
        var session = new AuthoringSession();
        session.Reopen(File.ReadAllBytes(projectPath));
        return session;
    }

    /// <summary>The case of the named local run, or of the last completed one of this kind. It is refused when today's code no longer builds the same case.</summary>
    private static (CfdRunRecord Local, TypedCaseModel Model, BurstUpload Upload) CaseOf(AuthoringSession session, BurstCaseKind kind, string? localRunId)
    {
        var local = session.ReadCfdLedger().Runs.Select(r => r.Run).LastOrDefault(r => localRunId is null
                ? r.CurrentState == CfdRunState.Completed && r.Execution is null && (r.Section is null) == (kind == BurstCaseKind.Wing) : r.RunId == localRunId)
            ?? throw new ContractError(AzureCodes.RequestInvalid, "The project holds no completed run of this kind from this computer, so there is nothing to compare with.");
        if ((local.Section is null) != (kind == BurstCaseKind.Wing)) throw new ContractError(AzureCodes.RequestInvalid, "The named run is of the other kind.");
        var model = CfdCaseRun.Model(session, kind == BurstCaseKind.Wing ? CfdCaseKind.Wing : CfdCaseKind.Section, local.Op, local.Water, local);
        return (local, model, BurstUpload.Of(model, session.AcceptedSourceOf(model.Inputs.AcceptedId) ?? throw new ContractError(AzureCodes.RequestInvalid, "The design of the run is not in the project.")));
    }

    internal static string Text<T>(T value) => JsonSerializer.Serialize(value, Json);

    private sealed class Project(AuthoringSession session, string path) : IBurstProject
    {
        public AuthoringSession Session => session;

        public async Task SaveAsync(CancellationToken ct)
        {
            await File.WriteAllBytesAsync(path + ".new", session.SaveImage(), ct).ConfigureAwait(false);
            File.Move(path + ".new", path, overwrite: true);
        }

        public async Task<byte[]?> ReadSavedAsync(CancellationToken ct) => await File.ReadAllBytesAsync(path, ct).ConfigureAwait(false);
    }
}
