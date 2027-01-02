using System.Globalization;
using CfdWorkbench.Core;
using CfdWorkbench.Core.CfdRun;

namespace CfdWorkbench.Analysis.CfdRun;

public sealed record CfdRunSummaryView(
    string RunId,
    string RunKey,
    string RunKey12,
    string? MeshHash,
    CfdRunState State,
    string StateDisplay,
    CfdRecordIntegrity Integrity,
    string? IntegrityWarning,
    string? ConvergedLabel,
    bool? MeshGatePassed,
    bool MeshGateIsScreenOnly,
    string MeshGateLabel,
    ResidualSummary? ResidualSummary,
    CfdRunResources Resources,
    string BackendLabel,
    bool CanResume,
    double AlphaDeg,
    double SpeedMs,
    string? ShapeLine = null);

public sealed record FailureExplanation(
    string RunId,
    string FailureCode,
    string Summary,
    string SuggestedNextStep,
    IReadOnlyList<int> CitedLineNumbers);

public sealed record CaseDiffProposal(
    string SourceRunId,
    int? MaxIterations = null,
    int? SurfaceLayers = null,
    double? ExpansionRatio = null,
    double? ClHalfBandCap = null,
    double? CdHalfBandCap = null,
    string? LogNote = null);

public sealed record CaseDiffValidationResult(
    bool Valid,
    bool CreatesNewDraftVersion,
    bool AutoLaunchAllowed,
    string Summary);

/// <summary>
/// Read-only UI projection for Wave 10D RunWorkspaceView and offline key-free AI-01/AI-11 validators
/// (docs/design/cfd-run-pipeline.md §7.3). Enforces LAB-01 three-part Converged labels and AI-05 data-only logs.
/// </summary>
public static class CfdRunProjection
{
    /// <summary>The LAB-01 three-part converged label of a run, or null when it is not intact, did not complete, or did not meet its
    /// criterion before the limit. Of a wing whose deviation is neither recorded nor given it says that the tip was not compared. Every surface that labels a run reads it here (the Run area, the guided CFD check).</summary>
    public static string? ConvergedLabel(CfdRunRecord run, bool intact, CfdShapeDeviation? derivedShape = null)
    {
        ArgumentNullException.ThrowIfNull(run);
        if (run.IsSu2) return null;
        bool outputsComplete = intact && run.CurrentState is CfdRunState.Completed or CfdRunState.CompletedResidualNotMet;
        var shape = run.ShapeDeviation ?? derivedShape;
        string? label = intact ? CfdRunStateMachine.FormatConvergedLabel(run.ResidualSummary, outputsComplete, run.MeshGate, shape) : null;
        return label is not null && run.Section is null && shape is null ? WingShapeCopy.ConvergedDeviationUnknown + label["Converged: ".Length..] : label;
    }

    /// <summary>Keep the saved event and its wording. Add today's evidence limits at display time.</summary>
    public static string StateDisplay(CfdRunRecord run, bool compact = false)
    {
        if (compact && run.CurrentState == CfdRunState.CompletedResidualNotMet)
            return run.IsSu2 ? "Convergence not judged" : "Residual not met"; // COPY-2087
        if (compact) return CfdRunStateMachine.DisplayString(run.CurrentState);
        string? reason = run.Events[^1].Reason;
        string state = CfdRunStateMachine.DisplayString(run.CurrentState, reason);
        if (!run.IsSu2 || run.ResidualSummary is null &&
            run.CurrentState is not (CfdRunState.Completed or CfdRunState.CompletedResidualNotMet)) return state;
        if (run.CurrentState == CfdRunState.CompletedResidualNotMet && reason == CfdRunStateMachine.Su2ResultLimits)
            state = CfdRunStateMachine.DisplayString(CfdRunState.Completed);
        return state + " · " + CfdRunStateMachine.Su2ResultLimits;
    }

    public static string MeshGateDisplay(CfdRunRecord run) =>
        run.IsSu2 ? "Mesh not proven" : MeshGateLabel(run.MeshGate); // COPY-2088

    /// <summary>The mesh gate's verdict as every surface shows it: not evaluated, screen only, passed with its branch, or failed with
    /// its count of failed checks.</summary>
    public static string MeshGateLabel(MeshGateResult? gate) => gate is null
        ? "Not evaluated"
        : gate.IsScreenOnly
            ? MeshGateEvaluator.ScreenOnlyLabel
            : gate.Passed
                ? $"Passed ({gate.Branch})"
                : $"Failed ({gate.Failures.Count} check(s))";

    /// <summary>
    /// The runs as every surface lists them. With <paramref name="session"/>, which holds the revisions, a run saved before its deviation was
    /// recorded gets it computed here where its mesh can be named (<see cref="CfdRunShape"/>); nothing of that is stored.
    /// </summary>
    public static IReadOnlyList<CfdRunSummaryView> ProjectLedger(CfdLedger ledger, AuthoringSession? session = null) =>
        ProjectLedger(ledger, session, shapeLookup: null);

    /// <summary>
    /// Projects the ledger using <paramref name="shapeLookup"/> when supplied (for non-blocking UI surfaces that measure older 3D runs off-thread),
    /// or synchronous <see cref="CfdRunShape.Of"/> when null.
    /// </summary>
    public static IReadOnlyList<CfdRunSummaryView> ProjectLedger(
        CfdLedger ledger,
        AuthoringSession? session,
        Func<CfdRunRecord, CfdRunShapeLookup>? shapeLookup)
    {
        ArgumentNullException.ThrowIfNull(ledger);
        var views = new List<CfdRunSummaryView>(ledger.Runs.Count);

        foreach (var stored in ledger.Runs)
        {
            var lookup = shapeLookup is not null
                ? shapeLookup(stored.Run)
                : ToLookup(CfdRunShape.Of(stored.Run, session));
            views.Add(ProjectRun(stored, lookup));
        }

        return views;
    }

    /// <summary>Projects one stored run with its resolved or pending tip-deviation status.</summary>
    public static CfdRunSummaryView ProjectRun(StoredCfdRun stored, CfdRunShapeLookup lookup)
    {
        ArgumentNullException.ThrowIfNull(stored);
        var run = stored.Run;
        bool intact = stored.Integrity == CfdRecordIntegrity.Intact;
        string stateDisplay = StateDisplay(run);
        string? convergedLabel = ConvergedLabel(run, intact, lookup.Shape);

        // Project today's verdicts without modifying the sealed run or losing its measured coefficients.
        var residuals = intact ? run.ResidualSummary : null;
        if (run.IsSu2 && residuals is not null)
            residuals = residuals with { Su2Unjudged = true, CriterionMet = false };

        string backendLabel = $"{run.BackendPin.Backend} {run.BackendPin.Version} ({run.BackendPin.Substrate})"
            + (run.BackendPin.VerifiedInstall ? "" : " · unverified install");

        string? shapeLine = !CfdRunShape.Applies(run)
            ? null
            : lookup.State switch
            {
                CfdRunShapeState.Pending => WingShapeCopy.Measuring,
                CfdRunShapeState.Failed => lookup.FailureReason ?? WingShapeCopy.ComparisonFailed(),
                _ => WingShapeCopy.Line(lookup.Shape, lookup.ComputedAfter)
            };

        return new CfdRunSummaryView(
            RunId: run.RunId,
            RunKey: run.RunKey,
            RunKey12: run.RunKey[..12],
            MeshHash: run.MeshHash,
            State: run.CurrentState,
            StateDisplay: stateDisplay,
            Integrity: stored.Integrity,
            IntegrityWarning: intact ? null : Labels.CfdPayloadFailed,
            ConvergedLabel: convergedLabel,
            MeshGatePassed: run.IsSu2 ? null : run.MeshGate?.Passed,
            MeshGateIsScreenOnly: run.MeshGate?.IsScreenOnly ?? false,
            MeshGateLabel: MeshGateDisplay(run),
            ResidualSummary: residuals,
            Resources: run.Resources,
            BackendLabel: backendLabel,
            CanResume: intact && run.CurrentState != CfdRunState.Completed
                && CfdResumeGate.RecordRefusal(run, run.IsSu2 ? CfdBackendKind.Su2 : CfdBackendKind.OpenFoamEsi) is null,
            AlphaDeg: run.Op.AlphaDeg,
            SpeedMs: run.Op.Speed,
            ShapeLine: shapeLine);
    }

    private static CfdRunShapeLookup ToLookup((CfdShapeDeviation? Shape, bool ComputedAfter) resolved) =>
        new(resolved.Shape, resolved.ComputedAfter, CfdRunShapeState.Known);

    private const string MeshNotMeasured =
        "The mesh check gave no result, so nothing is known about the mesh. Open Solver setup and check the solver, then choose Run again."; // COPY-2054

    private const string MeshFollowsTheShape =
        "The mesh has no quality controls: it follows the shape. Change the wing's shape, starting at the tip, then choose Run."; // COPY-2050

    private const string SectionMeshFollowsTheProfile =
        "The mesh has no quality controls: it follows the section. Change the section's profile or chord, then choose Run."; // COPY-2055

    private const string FirstCellTooTall =
        "The first cell on the wall is too tall for this speed. Lower the speed, then choose Run."; // COPY-2056

    private const string OrOneSection = " To check one section instead, choose 2D section (root station)."; // COPY-2057

    /// <summary>
    /// What to do about a refused mesh (FR-216), by the rows that failed. No route has a mesh setting in the Run area. Speed is advised only
    /// for y+ rows that were measured (the gate stores -1 for one that was not), which are the ones it changes at every step; a 2D section is
    /// not sent to the 2D section.
    /// </summary>
    private static string MeshGateNextStep(CfdRunRecord run)
    {
        bool section = run.Section is not null;
        string step = run.MeshGate is not { Failures: { Count: > 0 } failures } ? MeshNotMeasured
            : failures.All(f => f.Measure.StartsWith("YPlus", StringComparison.Ordinal))
                ? failures.Any(f => f.Observed >= 0) ? FirstCellTooTall : MeshNotMeasured
            : section ? SectionMeshFollowsTheProfile
            : MeshFollowsTheShape;
        return section ? step : step + OrOneSection;
    }

    /// <summary>
    /// Deterministic offline key-free failure explainer (AI-01): maps failure code, MeshGate failures, and
    /// cited line numbers from a redacted log excerpt with zero network calls.
    /// </summary>
    public static FailureExplanation ExplainFailure(CfdRunRecord run, string? redactedLogExcerpt = null)
    {
        ArgumentNullException.ThrowIfNull(run);
        var last = run.Events[^1];
        string code = last.Code ?? run.CurrentState.ToString();

        var cited = new List<int>();
        if (!string.IsNullOrEmpty(redactedLogExcerpt))
        {
            string[] lines = redactedLogExcerpt.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                string l = lines[i];
                if (l.Contains("FATAL", StringComparison.OrdinalIgnoreCase) ||
                    l.Contains("ERROR", StringComparison.OrdinalIgnoreCase) ||
                    l.Contains("REFUSED", StringComparison.OrdinalIgnoreCase) ||
                    l.Contains("bounding", StringComparison.OrdinalIgnoreCase) ||
                    l.Contains("missing", StringComparison.OrdinalIgnoreCase))
                {
                    cited.Add(i + 1);
                }
            }
        }

        string nextStep = code switch
        {
            "MESH-GATE-FAIL" => MeshGateNextStep(run),
            "CFD-NO-OUTPUTS" => "Inspect solver log excerpt for early abort and verify function-object output paths before retrying.",
            CfdCasePipelineService.OutputLostCode => "The solver's output did not reach the app. Choose Retry sample. If it happens again, open Solver setup and check the solver.", // COPY-2012
            "CFD-HARVEST-COLUMNS" => "Verify solver postProcessing output format matches pinned backend version before retrying.",
            "CFD-CHECKPOINT-INVALID" => "Checkpoint is incomplete or mismatched; use Retry sample for a clean start.",
            "CFD-UNSUPPORTED-PHYSICS" => "Switch to a backend supporting the requested physics or disable multiphase flags.",
            "smoke.banner" => "Re-run Guided Solver Setup to verify M1 Disallowing banner before launching CFD.",
            _ => "Review the cited log lines and use Retry sample or Preview case diff."
        };

        string detail = run.MeshGate is { Passed: false } mg && mg.Failures.Count > 0
            ? string.Join("; ", mg.Failures.Select(f => f.Message))
            : last.Reason ?? "Run did not complete.";

        string summary = string.Create(CultureInfo.InvariantCulture,
            $"Run {run.RunKey[..12]} stopped with {code}: {detail}");

        return new FailureExplanation(run.RunId, code, summary, nextStep, cited);
    }

    /// <summary>
    /// Offline typed CaseDiff validator (AI-11, AI-05): refuses mutating a Queued experiment (CFD-DIFF-IMMUTABLE),
    /// checks all numeric overrides are finite and in bounds, and guarantees log text can never auto-launch a run.
    /// </summary>
    public static CaseDiffValidationResult ValidateCaseDiffProposal(CaseDiffProposal proposal, bool experimentIsQueued)
    {
        ArgumentNullException.ThrowIfNull(proposal);
        if (experimentIsQueued)
            throw new ContractError("CFD-DIFF-IMMUTABLE", "Queued experiments are immutable; create a new Draft version to apply a case diff.");

        if (proposal.MaxIterations is { } iter && (iter < 10 || iter > 100_000))
            throw new ContractError("CFD-CASE-NONFINITE", "MaxIterations override is outside allowed bounds [10, 100000].");
        if (proposal.SurfaceLayers is { } layers && (layers < 10 || layers > 60))
            throw new ContractError("CFD-CASE-NONFINITE", "SurfaceLayers override is outside allowed bounds [10, 60].");
        if (proposal.ExpansionRatio is { } ratio && (!double.IsFinite(ratio) || ratio < 1.0 || ratio > 1.2))
            throw new ContractError("CFD-CASE-NONFINITE", "ExpansionRatio must be finite in [1.0, 1.2].");
        if (proposal.ClHalfBandCap is { } clCap && (!double.IsFinite(clCap) || clCap <= 0))
            throw new ContractError("CFD-CASE-NONFINITE", "ClHalfBandCap must be finite and positive.");
        if (proposal.CdHalfBandCap is { } cdCap && (!double.IsFinite(cdCap) || cdCap <= 0))
            throw new ContractError("CFD-CASE-NONFINITE", "CdHalfBandCap must be finite and positive.");

        // AI-05: LogNote is strictly quoted data and never alters disposition or triggers auto-launch.
        return new CaseDiffValidationResult(
            Valid: true,
            CreatesNewDraftVersion: true,
            AutoLaunchAllowed: false,
            Summary: "Typed case diff validated; accepting creates a new Draft version referencing the prior run.");
    }
}
