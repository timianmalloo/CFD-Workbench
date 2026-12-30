using CfdWorkbench.Core;

namespace CfdWorkbench.Analysis.Optimization;

public sealed record OptimizationProgress(
    string ExperimentId,
    int EvaluationsDone,
    int MaxEvaluations,
    int FeasibleCount,
    bool IsRunning,
    string Message);

public sealed record OptimizationRunOutcome(
    OptimizationExperiment Experiment,
    string TerminationReason,
    int EvaluationsRun,
    int FeasibleCount,
    int CandidateCount,
    bool Cancelled,
    bool StoppedAtDocSize,
    double WallMs,
    double? CancelLatencyMs,
    string? NotJudgedStatement = null)
{
    /// <summary>The designs the stiffness screen refused, as softer or as not to be sized, counted from the stored codes (FR-204).</summary>
    public int StiffnessRefusals => Experiment.Evaluations.Count(IsStiffnessRefusal);

    internal static bool IsStiffnessRefusal(OptimizationEvaluation evaluation) =>
        evaluation.RefusalCode == OptimizationEngine.StiffnessDeflectionCode ||
        evaluation.RefusalCode?.StartsWith("STIFFNESS-", StringComparison.Ordinal) == true;
}

/// <summary>
/// Dedicated local-tier multipoint optimization service (docs/design/local-optimization.md §2-3).
/// Uses IProgress&lt;OptimizationProgress&gt; (zero unsubscribed C# events), runs strictly in-process,
/// never mutates accepted geometry until explicit <see cref="AcceptCandidate"/> handoff (COMMIT-01).
/// </summary>
public sealed class OptimizationService
{
    private readonly AuthoringSession session;
    private readonly IWingMethod method;
    private readonly TimeProvider time;
    private readonly OptimizationEngine engine;

    public OptimizationService(AuthoringSession session, IWingMethod method, TimeProvider? time = null)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(method);
        this.session = session;
        this.method = method;
        this.time = time ?? TimeProvider.System;
        engine = new OptimizationEngine(method);
    }

    /// <summary>Freezes BackendPin = local · in-process and records an immutable Queued optimization experiment (XS-02, XS-03).</summary>
    public OptimizationExperiment Queue(
        OptimizationPreview preview,
        string name,
        string? seriesId = null,
        int version = 1,
        string? parentExperimentId = null)
    {
        ArgumentNullException.ThrowIfNull(preview);
        long started = time.GetTimestamp();
        string outcome = "OK";
        string expId = Guid.NewGuid().ToString("D");
        try
        {
            if (!preview.CanQueue || preview.Definition is null)
                throw new ContractError(preview.RefusalCode ?? "OPT-INVALID", preview.RefusalMessage ?? "Optimization definition is invalid.");
            if (string.IsNullOrWhiteSpace(name))
                throw new ContractError("OPT-NAME-EMPTY", "Optimization name cannot be empty.");

            string trimmed = name.Trim();
            if (trimmed.Length > OptimizationRecords.MaxNameLength)
                trimmed = trimmed[..OptimizationRecords.MaxNameLength];

            var def = preview.Definition;
            var pin = new BackendPin(
                SweepRecords.LocalBackendId,
                SweepRecords.LocalSubstrate,
                def.Tier,
                def.Method.Id,
                def.Method.Version,
                def.SettingsHash);

            var exp = OptimizationRecords.Seal(new OptimizationExperiment(
                Id: expId,
                SeriesId: seriesId ?? Guid.NewGuid().ToString("D"),
                Version: version,
                ParentExperimentId: parentExperimentId,
                Name: trimmed,
                DefinitionHash: "",
                Definition: def,
                BackendPin: pin,
                Events: [new OptimizationEvent(0, OptimizationEventKind.Queued, time.GetUtcNow())],
                Evaluations: [],
                Candidates: []));

            session.RecordOptimization(exp);
            return exp;
        }
        catch (ContractError ex) { outcome = ex.Code; throw; }
        finally
        {
            session.RecordOptimizationEvent("optimize.queue", outcome, time.GetElapsedTime(started).TotalMilliseconds, new OptimizationTelemetry
            {
                ExperimentId = expId,
                Version = version,
                Tier = preview.Definition?.Tier,
                Algorithm = preview.Definition?.Algorithm,
                FreeVariables = preview.FreeVariableCount,
                OperatingPoints = preview.OperatingPointCount,
                EvaluationsBudget = preview.MaxEvaluations,
                DocumentBytes = SafeDocumentBytes()
            });
        }
    }

    public async Task<OptimizationRunOutcome> RunAsync(
        string experimentId,
        CancellationToken cancellation = default,
        IProgress<OptimizationProgress>? progress = null)
    {
        var exp = FindRunnable(experimentId);
        byte[] baselineSource = session.AcceptedSourceOf(exp.Definition.DesignRef.AcceptedId)
            ?? throw new ContractError("DOC-REFERENCE", "Pinned accepted revision is not held by this session.");

        long started = time.GetTimestamp();
        bool stoppedDocSize = false;
        double? cancelLatencyMs = null;
        int feasible = 0;
        int recorded = 0;
        string? notJudged = OptimizationCopy.NotJudgedStatement(exp.Definition.Tier, exp.Definition.Constraints, exp.Definition.Variables);
        using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(cancellation);

        OptimizationSearchResult result = await Task.Run(() =>
        {
            return engine.Run(baselineSource, exp.Definition, eval =>
            {
                if (eval.Feasible) feasible++;
                try
                {
                    session.RecordOptimizationEvaluation(experimentId, eval);
                    recorded++;
                }
                catch (ContractError ex) when (ex.Code == "DOC-SIZE")
                {
                    stoppedDocSize = true;
                    linkedCts.Cancel();
                    return;
                }
                progress?.Report(new OptimizationProgress(
                    experimentId,
                    recorded,
                    exp.Definition.MaxEvaluations,
                    feasible,
                    true,
                    OptimizationCopy.RunningProgress(recorded, exp.Definition.MaxEvaluations, feasible, notJudged)));
            }, linkedCts.Token);
        }, CancellationToken.None).ConfigureAwait(false);

        string termination = stoppedDocSize ? "doc-size" : result.TerminationReason;
        bool userCancelled = result.Cancelled && !stoppedDocSize;
        if (userCancelled)
        {
            long mark = time.GetTimestamp();
            var latest = FindExperiment(experimentId);
            session.AppendOptimizationEvent(experimentId,
                new OptimizationEvent(latest.Events.Count, OptimizationEventKind.CancelRequested, time.GetUtcNow(), "Cancelled by user"));
            cancelLatencyMs = time.GetElapsedTime(mark).TotalMilliseconds;
        }

        if (result.Candidates.Count > 0 && !stoppedDocSize)
        {
            try
            {
                session.RecordOptimizationCandidates(experimentId, result.Candidates);
            }
            catch (ContractError ex) when (ex.Code == "DOC-SIZE")
            {
                stoppedDocSize = true;
                termination = "doc-size";
            }
        }

        var updated = FindExperiment(experimentId);
        double wallMs = time.GetElapsedTime(started).TotalMilliseconds;
        progress?.Report(new OptimizationProgress(
            experimentId,
            updated.Evaluations.Count,
            updated.Definition.MaxEvaluations,
            updated.Evaluations.Count(e => e.Feasible),
            false,
            notJudged is null ? OptimizationCopy.TerminationLabel(termination) : $"{OptimizationCopy.TerminationLabel(termination)}. {notJudged}"));

        session.RecordOptimizationEvent("optimize.run", stoppedDocSize ? "DOC-SIZE" : termination, wallMs, new OptimizationTelemetry
        {
            ExperimentId = experimentId,
            Version = updated.Version,
            Tier = updated.Definition.Tier,
            Algorithm = updated.Definition.Algorithm,
            FreeVariables = updated.Definition.Variables.Count(v => !v.Frozen),
            OperatingPoints = updated.Definition.OperatingPoints.Count,
            EvaluationsBudget = updated.Definition.MaxEvaluations,
            EvaluationsRun = updated.Evaluations.Count,
            FeasibleCount = updated.Evaluations.Count(e => e.Feasible),
            CandidateCount = updated.Candidates.Count,
            TerminationReason = termination,
            Cancelled = userCancelled,
            WallMs = wallMs,
            CancelLatencyMs = cancelLatencyMs,
            DocumentBytes = SafeDocumentBytes()
        });

        return new OptimizationRunOutcome(
            Experiment: updated,
            TerminationReason: termination,
            EvaluationsRun: updated.Evaluations.Count,
            FeasibleCount: updated.Evaluations.Count(e => e.Feasible),
            CandidateCount: updated.Candidates.Count,
            Cancelled: userCancelled,
            StoppedAtDocSize: stoppedDocSize,
            WallMs: wallMs,
            CancelLatencyMs: cancelLatencyMs,
            NotJudgedStatement: notJudged);
    }

    public OptimizationExperiment Archive(string experimentId, string? reason = null)
    {
        long started = time.GetTimestamp();
        var exp = FindExperiment(experimentId);
        if (exp.IsArchived) return exp;
        session.AppendOptimizationEvent(experimentId,
            new OptimizationEvent(exp.Events.Count, OptimizationEventKind.Archived, time.GetUtcNow(), reason));
        var updated = FindExperiment(experimentId);
        session.RecordOptimizationEvent("optimize.archive", "OK", time.GetElapsedTime(started).TotalMilliseconds, new OptimizationTelemetry
        {
            ExperimentId = experimentId,
            Version = updated.Version,
            DocumentBytes = SafeDocumentBytes()
        });
        return updated;
    }

    /// <summary>Explicit user Accept into CAD: creates one atomic undoable AcceptedRow via Core HandoffOptimizationCandidate.</summary>
    public string AcceptCandidate(string experimentId, string candidateId)
    {
        long started = time.GetTimestamp();
        string outcome = "OK";
        string? acceptedId = null;
        try
        {
            acceptedId = session.HandoffOptimizationCandidate(experimentId, candidateId, Guid.NewGuid().ToString("D"));
            return acceptedId;
        }
        catch (ContractError ex) { outcome = ex.Code; throw; }
        finally
        {
            session.RecordOptimizationEvent("optimize.accept", outcome, time.GetElapsedTime(started).TotalMilliseconds, new OptimizationTelemetry
            {
                ExperimentId = experimentId,
                CandidateId = candidateId,
                AcceptedId = acceptedId,
                DocumentBytes = SafeDocumentBytes()
            });
        }
    }

    private OptimizationExperiment FindExperiment(string experimentId) =>
        session.ReadOptimizations().FirstOrDefault(s => s.Experiment.Id == experimentId)?.Experiment
        ?? throw new ContractError("DOC-REFERENCE", $"Optimization experiment '{experimentId}' not found.");

    private OptimizationExperiment FindRunnable(string experimentId)
    {
        var stored = session.ReadOptimizations().FirstOrDefault(s => s.Experiment.Id == experimentId)
            ?? throw new ContractError("DOC-REFERENCE", $"Optimization experiment '{experimentId}' not found.");
        if (stored.Integrity != OptimizationIntegrity.Intact)
            throw new ContractError("DOC-INTEGRITY", "Optimization definition failed integrity check.");
        if (!stored.Experiment.IsQueued)
            throw new ContractError("OPT-NOT-QUEUED", "Optimization experiment must be queued before running.");
        if (stored.Experiment.IsArchived)
            throw new ContractError("OPT-ARCHIVED", "Archived optimization experiment cannot be run.");
        if (stored.Experiment.Evaluations.Count > 0)
            throw new ContractError("OPT-ALREADY-RUN", "This optimization version has already been executed; create a new version to run again.");
        return stored.Experiment;
    }

    private int? SafeDocumentBytes()
    {
        try { return session.DocumentBytes(); }
        catch (ContractError) { return null; }
    }
}
