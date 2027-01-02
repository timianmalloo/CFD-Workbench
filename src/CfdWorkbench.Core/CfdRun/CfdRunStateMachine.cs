using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace CfdWorkbench.Core.CfdRun;

/// <summary>All 11 Area 5 CFD run states (spec A5.10, docs/design/cfd-run-pipeline.md §6.1).</summary>
[JsonConverter(typeof(CfdRunStateConverter))]
public enum CfdRunState
{
    Pending,
    Unsupported,
    Readiness,
    Meshing,
    MeshGate,
    Solving,
    Harvesting,
    Completed,
    CompletedResidualNotMet,
    Failed,
    Cancelled
}

public sealed record StateTransitionResult(bool Legal, string? Code, string? Reason);

public sealed record ResidualWindowInput(
    IReadOnlyDictionary<string, (double FirstInitialResidual, double FinalInitialResidual)> EquationInitialResiduals,
    IReadOnlyList<double> ClSeries,
    IReadOnlyList<double> CdSeries,
    IReadOnlyList<double> CmSeries,
    int AveragingWindowIterations,
    double ResidualDropTarget = 1e-3,
    double ClHalfBandCap = 1e-3,
    double CdHalfBandCap = 2e-4,
    int? TurbulenceBoundingCountInWindow = 0,
    bool RanToIterationLimit = false);

/// <summary>
/// Pure 11-state CFD run state machine, DR-F2-1 residual criterion, and LAB-01 three-part Converged label
/// (docs/design/cfd-run-pipeline.md §6). All method names strictly avoid ArchitectureTests banned verbs.
/// </summary>
public static class CfdRunStateMachine
{
    public const int MinimumAveragingWindowIterations = 20;
    /// <summary>The drift estimate is multiplied by this before it is judged (FR-075): the geometric tail reads low, because the
    /// slower part of the settling shows only later (by 2.5 times on the FR-074 medium mesh). Measured on three histories of one
    /// wing, not derived: docs/design/cfd-run-pipeline.md §6.2.</summary>
    public const double DriftMargin = 3.0;

    /// <summary>The fewest averaging windows the drift estimate needs: three window means, now and one window ago.</summary>
    public const int DriftWindows = 4;

    public const string DriftNotCheckedClause = "remaining drift not checked";

    public const string SingleMeshUncertaintyClause = "grid uncertainty not quantified (single mesh)";

    public const string Su2ResultLimits = "convergence not judged · forces compared with nothing · mesh not proven"; // COPY-2080

    public static bool IsTerminal(CfdRunState state) => state is
        CfdRunState.Unsupported or
        CfdRunState.Completed or
        CfdRunState.CompletedResidualNotMet or
        CfdRunState.Failed or
        CfdRunState.Cancelled;

    public static string DisplayString(CfdRunState state, string? reason = null) => state switch
    {
        CfdRunState.Pending => "Pending",
        CfdRunState.Unsupported => "Unsupported",
        CfdRunState.Readiness => "Readiness",
        CfdRunState.Meshing => "Meshing",
        CfdRunState.MeshGate => "Mesh gate",
        CfdRunState.Solving => "Solving",
        CfdRunState.Harvesting => "Harvesting",
        CfdRunState.Completed => "Completed",
        CfdRunState.CompletedResidualNotMet => $"Completed — residual criterion not met ({(string.IsNullOrWhiteSpace(reason) ? "ran to limit" : reason)})",
        CfdRunState.Failed => string.IsNullOrWhiteSpace(reason) ? "Failed" : $"Failed ({reason})",
        CfdRunState.Cancelled => "Cancelled",
        _ => throw new ArgumentOutOfRangeException(nameof(state))
    };

    /// <summary>Initial Pending state event (safe name; avoids banned Begin* prefix).</summary>
    public static CfdRunStateEvent CreatePending(string runId, DateTimeOffset atUtc)
    {
        NativeProject.Uuid(runId);
        return new CfdRunStateEvent(0, CfdRunState.Pending, atUtc, null, null);
    }

    /// <summary>Pure transition legality check against the 11-state matrix (docs/design/cfd-run-pipeline.md §6.1).</summary>
    public static StateTransitionResult EvaluateTransition(CfdRunState current, CfdRunState next, string? code = null, string? reason = null)
    {
        _ = code;
        _ = reason;
        bool legal = (current, next) switch
        {
            (CfdRunState.Pending, CfdRunState.Unsupported) => true,
            (CfdRunState.Pending, CfdRunState.Readiness) => true,
            (CfdRunState.Pending, CfdRunState.Cancelled) => true,
            (CfdRunState.Pending, CfdRunState.Failed) => true,

            (CfdRunState.Readiness, CfdRunState.Meshing) => true,
            (CfdRunState.Readiness, CfdRunState.Solving) => true, // Validated checkpoint resume
            (CfdRunState.Readiness, CfdRunState.Failed) => true,
            (CfdRunState.Readiness, CfdRunState.Cancelled) => true,

            (CfdRunState.Meshing, CfdRunState.MeshGate) => true,
            (CfdRunState.Meshing, CfdRunState.Failed) => true,
            (CfdRunState.Meshing, CfdRunState.Cancelled) => true,

            (CfdRunState.MeshGate, CfdRunState.Solving) => true,
            (CfdRunState.MeshGate, CfdRunState.Failed) => true,
            (CfdRunState.MeshGate, CfdRunState.Cancelled) => true,

            (CfdRunState.Solving, CfdRunState.Harvesting) => true,
            (CfdRunState.Solving, CfdRunState.Failed) => true,
            (CfdRunState.Solving, CfdRunState.Cancelled) => true,

            (CfdRunState.Harvesting, CfdRunState.Completed) => true,
            (CfdRunState.Harvesting, CfdRunState.CompletedResidualNotMet) => true,
            (CfdRunState.Harvesting, CfdRunState.Failed) => true,
            (CfdRunState.Harvesting, CfdRunState.Cancelled) => true,

            _ => false
        };

        return legal
            ? new StateTransitionResult(true, null, null)
            : new StateTransitionResult(false, "CFD-STATE-INVALID", $"Illegal CFD run state transition {current} -> {next}.");
    }

    public static IReadOnlyList<CfdRunStateEvent> AppendEvent(
        IReadOnlyList<CfdRunStateEvent> events,
        CfdRunState next,
        DateTimeOffset atUtc,
        string? code = null,
        string? reason = null,
        double? elapsedMs = null)
    {
        Guard.Require(events is not null && events.Count > 0, "CFD-STATE-INVALID");
        var check = EvaluateTransition(events![^1].State, next, code, reason);
        if (!check.Legal)
            throw new ContractError(check.Code!, check.Reason!);

        var nextList = new List<CfdRunStateEvent>(events.Count + 1);
        nextList.AddRange(events);
        nextList.Add(new CfdRunStateEvent(events.Count, next, atUtc, code, reason, elapsedMs));
        return nextList;
    }

    /// <summary>Appends legal Cancelled terminal event (safe name; avoids ArchitectureTests banned 'Cancel').</summary>
    public static IReadOnlyList<CfdRunStateEvent> TransitionToCancelled(
        IReadOnlyList<CfdRunStateEvent> events,
        DateTimeOffset atUtc,
        string reason) =>
        AppendEvent(events, CfdRunState.Cancelled, atUtc, "CFD-CANCELLED", reason);

    /// <summary>Appends legal Failed terminal event (safe name; avoids banned Apply* prefix).</summary>
    public static IReadOnlyList<CfdRunStateEvent> TransitionToFailed(
        IReadOnlyList<CfdRunStateEvent> events,
        DateTimeOffset atUtc,
        string code,
        string reason) =>
        AppendEvent(events, CfdRunState.Failed, atUtc, code, reason);

    /// <summary>
    /// Pure DR-F2-1 residual criterion (Ruling 65, and FR-075's drift part; docs/design/cfd-run-pipeline.md §6.2):
    /// (1) max_e(r_final / r_first) &lt;= target (default 1e-3);
    /// (2) CL &amp; CD averaging-window half-bands U_I &lt;= caps over >= 20 iterations;
    /// (3) zero turbulence bounding events, from a solver log read to the run's last iteration (a null count is not zero);
    /// (4) the drift CL &amp; CD still have to come &lt;= the same caps (<see cref="DriftToCome"/>).
    /// </summary>
    public static ResidualSummary EvaluateResiduals(ResidualWindowInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        Guard.Require(input.EquationInitialResiduals is not null && input.EquationInitialResiduals.Count > 0, "CFD-RESIDUAL-INVALID");
        Guard.Require(input.ClSeries is not null && input.ClSeries.Count > 0 &&
                      input.CdSeries is not null && input.CdSeries.Count == input.ClSeries.Count &&
                      input.AveragingWindowIterations >= 1, "CFD-RESIDUAL-INVALID");
        Guard.Require(double.IsFinite(input.ResidualDropTarget) && input.ResidualDropTarget > 0 &&
                      double.IsFinite(input.ClHalfBandCap) && input.ClHalfBandCap > 0 &&
                      double.IsFinite(input.CdHalfBandCap) && input.CdHalfBandCap > 0 &&
                      input.TurbulenceBoundingCountInWindow is null or >= 0, "CFD-RESIDUAL-INVALID");

        double maxRatio = 0.0;
        foreach (var (_, (first, final)) in input.EquationInitialResiduals!)
        {
            if (!double.IsFinite(first) || !double.IsFinite(final) || first <= 0.0 || final < 0.0)
                throw new ContractError("CFD-RESIDUAL-INVALID", "Non-finite or non-positive initial residual encountered.");
            double ratio = final / first;
            Guard.Require(double.IsFinite(ratio), "CFD-RESIDUAL-INVALID");
            if (ratio > maxRatio) maxRatio = ratio;
        }

        int window = Math.Min(input.AveragingWindowIterations, input.ClSeries!.Count);
        var (clMean, clHalf) = WindowStats(input.ClSeries, window, 0);
        var (cdMean, cdHalf) = WindowStats(input.CdSeries!, window, 0);
        double cmMean = input.CmSeries is { Count: > 0 } ? WindowStats(input.CmSeries, Math.Min(window, input.CmSeries.Count), 0).Mean : 0.0;
        double? clDrift = DriftToCome(input.ClSeries, input.AveragingWindowIterations, input.ClHalfBandCap);
        double? cdDrift = DriftToCome(input.CdSeries!, input.AveragingWindowIterations, input.CdHalfBandCap);

        bool part1Drop = maxRatio <= input.ResidualDropTarget;
        bool part2Stationary = window >= MinimumAveragingWindowIterations &&
                               clHalf <= input.ClHalfBandCap &&
                               cdHalf <= input.CdHalfBandCap;
        bool part3CleanTurbulence = input.TurbulenceBoundingCountInWindow == 0;
        bool part4Settled = clDrift <= input.ClHalfBandCap && cdDrift <= input.CdHalfBandCap;   // a null estimate is not settled

        return new ResidualSummary(
            MaxInitialResidualRatio: maxRatio,
            ClWindowMean: clMean,
            CdWindowMean: cdMean,
            CmWindowMean: cmMean,
            ClHalfBandUi: clHalf,
            CdHalfBandUi: cdHalf,
            ClHalfBandCap: input.ClHalfBandCap,
            CdHalfBandCap: input.CdHalfBandCap,
            AveragingWindowIterations: window,
            TurbulenceBoundingCountInWindow: input.TurbulenceBoundingCountInWindow,
            RanToIterationLimit: input.RanToIterationLimit,
            // A solve stopped by its iteration limit ran out of iterations; it did not converge (CFD lens F2, run f2ced503).
            CriterionMet: part1Drop && part2Stationary && part3CleanTurbulence && part4Settled && !input.RanToIterationLimit,
            ClDriftToCome: clDrift,
            CdDriftToCome: cdDrift);
    }

    /// <summary>
    /// How far a force coefficient still is from the value it is settling to, times <see cref="DriftMargin"/> (FR-075). The
    /// half-band bounds the movement inside one window, not the movement to come: a force that settles slowly is inside its
    /// band while it is still several bands from its final value. The estimate is the rest of a geometric series through the
    /// steps between three window means, and the larger of that estimate now and one window ago: a force that overshoots and
    /// turns back has small, shrinking steps at the turn, so one estimate alone reads near zero there (CFD lens, FR-075).
    /// Null when the steps do not shrink (ratio 0.9 or more) or the history is shorter than four windows: the force cannot
    /// be called settled.
    /// </summary>
    public static double? DriftToCome(IReadOnlyList<double> series, int window, double cap)
    {
        ArgumentNullException.ThrowIfNull(series);
        Guard.Require(window >= 1 && double.IsFinite(cap) && cap > 0, "CFD-RESIDUAL-INVALID");
        if (series.Count / DriftWindows < window) return null;
        double[] means = [.. Enumerable.Range(0, DriftWindows).Select(back => WindowStats(series, window, back).Mean)];
        return GeometricRest(means[2], means[1], means[0], cap) is { } now && GeometricRest(means[3], means[2], means[1], cap) is { } before
            ? Math.Max(now, before)
            : null;
    }

    private static double? GeometricRest(double first, double middle, double last, double cap)
    {
        double earlier = middle - first, step = last - middle;
        double ratio = earlier != 0.0 ? step / earlier : 0.0;
        Guard.Require(double.IsFinite(earlier) && double.IsFinite(step) && double.IsFinite(ratio), "CFD-RESIDUAL-INVALID");
        // A step under a thousandth of the cap would need a thousand more windows to cross it; its ratio is rounding (a zero lift).
        // A step that turned back (ratio at or below 0) has no geometric rest: the step itself is the estimate.
        double rest = DriftMargin * Math.Abs(step);
        if (Math.Abs(step) > 1e-3 * cap && ratio > 0.0)
        {
            if (ratio >= 0.9) return null;
            rest = rest * ratio / (1.0 - ratio);
        }
        Guard.Require(double.IsFinite(rest), "CFD-RESIDUAL-INVALID");
        return rest;
    }

    /// <summary>
    /// Why a run that ended <see cref="CfdRunState.CompletedResidualNotMet"/> did, in the words its state shows; null when the criterion is
    /// met. <paramref name="solverLogReadTo"/> is the iteration the harvester read the solver log to, when it stopped short.
    /// </summary>
    public static string? CriterionShortfall(ResidualSummary summary, int? solverLogReadTo = null)
    {
        ArgumentNullException.ThrowIfNull(summary);
        if (summary.Su2Unjudged) return Su2ResultLimits;
        if (summary.CriterionMet) return null;
        if (summary.TurbulenceBoundingCountInWindow is null)
            return solverLogReadTo is { } last
                ? string.Create(CultureInfo.InvariantCulture, $"the solver log was not read past iteration {last}")
                : "the solver log was not read to its end"; // COPY-2008
        if (summary.RanToIterationLimit) return "ran to limit";
        if (summary.TurbulenceBoundingCountInWindow > 0) return "the turbulence variable was bounded";
        if (summary.ClHalfBandUi > summary.ClHalfBandCap || summary.CdHalfBandUi > summary.CdHalfBandCap) return "Cl or Cd not steady";
        if (summary.ClDriftToCome is null || summary.CdDriftToCome is null) return "Cl or Cd not settling, or too few iterations to tell";
        if (summary.ClDriftToCome > summary.ClHalfBandCap || summary.CdDriftToCome > summary.CdHalfBandCap) return "Cl or Cd still drifting";
        return "residuals did not fall far enough";
    }

    /// <summary>
    /// Pure LAB-01 three-part Converged label formatter (spec A7:1295, docs/design/cfd-run-pipeline.md §6.3).
    /// Returns null unless outputsComplete and summary.CriterionMet hold, the solve did not stop at its iteration limit, and the
    /// run's final mesh gate (the post-solve one, with y+) passed: residuals alone labelled a run whose y+ failed the gate.
    /// A screen-only gate has not judged y+ (a resumed run whose residual criterion is not met, or a wall-function resume, stays
    /// screen-only), so it earns no label. A resumed wall-resolved run whose criterion is met is judged on its own y+ (FR-071).
    /// </summary>
    public static string? FormatConvergedLabel(ResidualSummary? summary, bool outputsComplete, MeshGateResult? meshGate, CfdShapeDeviation? shape = null)
    {
        if (meshGate is not { Passed: true, IsScreenOnly: false }) return null;
        if (!outputsComplete || summary is null || summary.Su2Unjudged || !summary.CriterionMet || summary.RanToIterationLimit || summary.TurbulenceBoundingCountInWindow is null) return null;
        if (!double.IsFinite(summary.MaxInitialResidualRatio)) return null;
        // Only a record saved before the drift check can meet its criterion without an estimate; its label says what was not checked.
        string drift = summary.ClDriftToCome is null || summary.CdDriftToCome is null ? DriftNotCheckedClause + " · " : "";
        return string.Create(
            CultureInfo.InvariantCulture,
            $"{(WingShapeRule.Flagged(shape) ? WingShapeCopy.ConvergedOnMeshedShape : "Converged: ")}residuals <= {summary.MaxInitialResidualRatio:0.0e+00} · outputs complete · {drift}{SingleMeshUncertaintyClause}");
    }

    /// <summary>The mean and half-band of one window of the series, counted back from its end (0 is the last window).</summary>
    private static (double Mean, double HalfBand) WindowStats(IReadOnlyList<double> values, int window, int windowsBack)
    {
        double min = double.PositiveInfinity;
        double max = double.NegativeInfinity;
        double sum = 0.0;
        int end = values.Count - windowsBack * window;
        for (int i = end - window; i < end; i++)
        {
            double v = values[i];
            if (!double.IsFinite(v))
                throw new ContractError("CFD-RESIDUAL-INVALID", "Force coefficient window contains a non-finite value.");
            if (v < min) min = v;
            if (v > max) max = v;
            sum += v;
        }
        double halfBand = 0.5 * (max - min);
        if (!double.IsFinite(sum) || !double.IsFinite(halfBand))
            throw new ContractError("CFD-RESIDUAL-INVALID", "Force statistics are not finite."); // COPY-2084
        return (sum / window, halfBand);
    }
}

internal sealed class CfdRunStateConverter : JsonConverter<CfdRunState>
{
    public override CfdRunState Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        string? token = reader.GetString();
        return token switch
        {
            "pending" => CfdRunState.Pending,
            "unsupported" => CfdRunState.Unsupported,
            "readiness" => CfdRunState.Readiness,
            "meshing" => CfdRunState.Meshing,
            "mesh-gate" => CfdRunState.MeshGate,
            "solving" => CfdRunState.Solving,
            "harvesting" => CfdRunState.Harvesting,
            "completed" => CfdRunState.Completed,
            "completed-residual-not-met" => CfdRunState.CompletedResidualNotMet,
            "failed" => CfdRunState.Failed,
            "cancelled" => CfdRunState.Cancelled,
            _ => throw new JsonException($"Unknown CFD run state '{token}'.")
        };
    }

    public override void Write(Utf8JsonWriter writer, CfdRunState value, JsonSerializerOptions options)
    {
        string token = value switch
        {
            CfdRunState.Pending => "pending",
            CfdRunState.Unsupported => "unsupported",
            CfdRunState.Readiness => "readiness",
            CfdRunState.Meshing => "meshing",
            CfdRunState.MeshGate => "mesh-gate",
            CfdRunState.Solving => "solving",
            CfdRunState.Harvesting => "harvesting",
            CfdRunState.Completed => "completed",
            CfdRunState.CompletedResidualNotMet => "completed-residual-not-met",
            CfdRunState.Failed => "failed",
            CfdRunState.Cancelled => "cancelled",
            _ => throw new JsonException($"Unknown CFD run state '{value}'.")
        };
        writer.WriteStringValue(token);
    }
}
