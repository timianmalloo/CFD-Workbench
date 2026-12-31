using CfdWorkbench.Analysis.CfdRun;
using CfdWorkbench.Core;
using CfdWorkbench.Core.CfdRun;
using CfdWorkbench.Core.Studio;

namespace CfdWorkbench.Analysis.Studio;

/// <summary>Starts one case: builds it from the open foil and runs it, hearing its progress. Studio passes the controller's run, the command line its own.</summary>
public delegate Task<CfdPipelineOutcome> StudioCaseRunner(Func<AuthoringSession, TypedCaseModel> build, IProgress<CfdRunProgress> progress, CancellationToken ct);

/// <summary>A point's run as it goes: the solver's progress and, once built, the case it solves (a live monitor reads its flow).</summary>
public sealed record StudioPointProgress(CfdRunProgress Now, TypedCaseModel? Model);

/// <summary>
/// How one point of a plan ended. <see cref="Outcome"/> is null when the point never became a run (it was stopped first, or the foil
/// changed). A converged run has its flow read and written beside it (<see cref="FlowPath"/>), or <see cref="FlowError"/> says why not.
/// </summary>
public sealed record StudioPointResult(int Index, CfdPipelineOutcome? Outcome, FlowArtifactBundle? Flow, string? FlowPath, string? FlowError,
    bool Stopped, string? Error)
{
    public string? RunId => Outcome?.Run.RunId;
    public bool Converged => Outcome?.ConvergedLabel is not null;
    /// <summary>When the run that this point took its result from was made, for a point that was solved before (FR-226); null for one that was solved now.</summary>
    public DateTimeOffset? StoredFrom { get; init; }
    public bool Cancelled => Stopped || Outcome?.Run.CurrentState == CfdRunState.Cancelled;
}

/// <summary>
/// The one way a confirmed Studio plan is solved, by Studio and by the command line (Ruling 333 change 2: no second copy): the points
/// one after another, each a run of the wing case, its flow read from the converged run and written with it (<see cref="StudioFlowStore"/>).
/// </summary>
public static class StudioPlanRunner
{
    /// <summary>
    /// Solves <paramref name="plan"/>'s points in order. <paramref name="starting"/> gives a point's progress sink as it starts;
    /// <paramref name="ended"/> hears each point as it ends and says whether the next one starts. A stop or a cancelled point ends the plan.
    /// A point that the open foil's project already holds a converged run of, with its flow still under <paramref name="runsRoot"/> (null: the
    /// product's), gives that run and starts nothing (FR-226).
    /// </summary>
    public static async Task<IReadOnlyList<StudioPointResult>> RunAsync(StudioSolvePlan plan, StudioCaseRunner run,
        Func<int, IProgress<StudioPointProgress>?>? starting = null, Func<StudioPointResult, Task<bool>>? ended = null, CancellationToken ct = default, string? runsRoot = null)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(run);
        var results = new List<StudioPointResult>(plan.Points.Count);
        for (int i = 0; i < plan.Points.Count && !ct.IsCancellationRequested; i++)
        {
            var result = await SolvePointAsync(plan, i, run, starting?.Invoke(i), ct, runsRoot ?? LocalCfdRunSubstrateFactory.ProductRunsRoot()).ConfigureAwait(ConfigureAwaitOptions.ContinueOnCapturedContext);
            results.Add(result);
            bool next = ended is null || await ended(result).ConfigureAwait(ConfigureAwaitOptions.ContinueOnCapturedContext);
            if (result.Cancelled || !next) break;
        }
        return results;
    }

    /// <summary>Solves point <paramref name="index"/>; a converged run's flow is read off the calling thread and written beside the run. With
    /// <paramref name="storedRunsRoot"/> a point that was solved before is taken from the project; a study looks for its own (skip-done).</summary>
    public static async Task<StudioPointResult> SolvePointAsync(StudioSolvePlan plan, int index, StudioCaseRunner run,
        IProgress<StudioPointProgress>? progress = null, CancellationToken ct = default, string? storedRunsRoot = null)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(run);
        TypedCaseModel? model = null;
        string? caseDirectory = null;
        var tap = new Tap(now =>
        {
            caseDirectory = now.CaseDirectory ?? caseDirectory;
            progress?.Report(new StudioPointProgress(now, model));
        });
        CfdPipelineOutcome outcome;
        StudioPointResult? stored = null;
        try
        {
            outcome = await run(session =>
            {
                model = plan.Model(session, plan.Points[index]);
                // The case is built before anything starts, so a result that is there already ends the run here.
                if (storedRunsRoot is not null && (stored = Stored(session, model.ComputeCaseKey(), index, storedRunsRoot)) is not null) throw new SolvedBeforeException();
                return model;
            }, tap, ct).ConfigureAwait(ConfigureAwaitOptions.ContinueOnCapturedContext);
        }
        catch (SolvedBeforeException) { return stored!; }
        catch (OperationCanceledException) { return new(index, null, null, null, null, true, null); }
        catch (Exception ex) { return new(index, null, null, null, null, false, (ex as ContractError)?.Reason ?? ex.Message); }
        if (outcome.ConvergedLabel is null || model is null) return new(index, outcome, null, null, null, false, null);

        // The run stands whatever its flow files hold, so a flow that cannot be read is said beside the result.
        try
        {
            var request = plan.FlowRequest(model, outcome.Run.RunId, caseDirectory ?? throw new IOException("the case folder is not known"));
            var (flow, path) = await Task.Run(() => StudioFlowStore.ExtractAndWrite(request), CancellationToken.None).ConfigureAwait(ConfigureAwaitOptions.ContinueOnCapturedContext);
            return new(index, outcome, flow, path, null, false, null);
        }
        catch (Exception ex) { return new(index, outcome, null, null, (ex as ContractError)?.Reason ?? ex.Message, false, null); }
    }

    private sealed class SolvedBeforeException : Exception;

    /// <summary>The newest converged run of <paramref name="runKey"/> in the project, with its flow; null when there is none, or its flow is gone.</summary>
    private static StudioPointResult? Stored(AuthoringSession session, string runKey, int index, string runsRoot)
    {
        var ledger = session.ReadCfdLedger();
        var labels = CfdRunProjection.ProjectLedger(ledger, session).Where(v => v.RunKey == runKey && v.ConvergedLabel is not null).ToDictionary(v => v.RunId, v => v.ConvergedLabel, StringComparer.Ordinal);
        foreach (var run in ledger.Runs.Select(s => s.Run).Reverse().Where(r => labels.ContainsKey(r.RunId)))
            if (StudioFlowStore.Of(run, runsRoot) is var (flow, path))
                return new StudioPointResult(index, new CfdPipelineOutcome(run, [], labels[run.RunId]), flow, path, null, false, null) { StoredFrom = run.Events[^1].AtUtc };
        return null;
    }

    /// <summary>Hears progress on the reporting thread, so the case folder is known as soon as the run reports it.</summary>
    private sealed class Tap(Action<CfdRunProgress> heard) : IProgress<CfdRunProgress>
    {
        public void Report(CfdRunProgress value) => heard(value);
    }
}

/// <summary>
/// Where a run's flow is kept: <c>&lt;run folder&gt;/flow/&lt;BundleId&gt;.cfdflow.json</c>, inside the run's folder and outside the mesh and
/// field directories that retention trims (Ruling 333 D6), so the flow stays with its run's record and logs.
/// </summary>
public static class StudioFlowStore
{
    public const string FolderName = "flow";

    /// <summary>Reads the converged run's flow from its case and writes it into the case's <see cref="FolderName"/> folder. The one bundle writer.</summary>
    public static (FlowArtifactBundle Flow, string Path) ExtractAndWrite(FlowExtractionRequest request, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var flow = FlowArtifactExtractor.Extract(request, ct);
        return (flow, FlowArtifactExtractor.WriteBundle(flow, Path.Combine(request.CaseDirectory, FolderName)));
    }

    /// <summary>
    /// The flow of the newest converged wing run of <paramref name="surfaceHash"/> in <paramref name="ledger"/>, read from its folder under
    /// <paramref name="runsRoot"/> (<c>&lt;runsRoot&gt;/&lt;one folder per Run&gt;/runs/&lt;run key&gt;</c>), or null when none is there.
    /// A newer converged run whose flow is gone (moved to another computer, or deleted) gives way to an older one that has it.
    /// </summary>
    public static FlowArtifactBundle? Newest(CfdLedger ledger, string surfaceHash, string runsRoot)
    {
        ArgumentNullException.ThrowIfNull(ledger);
        var converged = CfdRunProjection.ProjectLedger(ledger).Where(v => v.ConvergedLabel is not null).Select(v => v.RunId).ToHashSet(StringComparer.Ordinal);
        // The ledger is appended in order, so the last run is the newest.
        foreach (var run in ledger.Runs.Select(s => s.Run).Reverse())
        {
            if (!converged.Contains(run.RunId) || run.Section is not null || run.Inputs.SurfaceHash != surfaceHash) continue;
            if (Of(run, runsRoot) is var (flow, _)) return flow;
        }
        return null;
    }

    /// <summary>The flow of <paramref name="run"/> and its file under <paramref name="runsRoot"/>, or null.</summary>
    internal static (FlowArtifactBundle Flow, string Path)? Of(CfdRunRecord run, string runsRoot)
    {
        foreach (string file in Files(runsRoot, run.RunKey))
        {
            try
            {
                var flow = FlowArtifactExtractor.ReadBundle(file);
                if (flow.Provenance.RunId == run.RunId && flow.Provenance.SurfaceHash == run.Inputs.SurfaceHash) return (flow, file);
            }
            catch (Exception ex) when (ex is ContractError or IOException or UnauthorizedAccessException) { }   // a damaged copy is no flow of this run
        }
        return null;
    }

    private static IEnumerable<string> Files(string runsRoot, string runKey)
    {
        if (!Directory.Exists(runsRoot)) yield break;
        foreach (string folder in Directory.EnumerateDirectories(runsRoot))
        {
            string flows = Path.Combine(folder, "runs", runKey, FolderName);
            if (Directory.Exists(flows))
                foreach (string file in Directory.EnumerateFiles(flows, "*" + FlowArtifactExtractor.BundleExtension))
                    yield return file;
        }
    }
}
