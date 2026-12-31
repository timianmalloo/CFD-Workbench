using System.Globalization;
using CfdWorkbench.Core;

namespace CfdWorkbench.Analysis.Optimization;

public sealed record ParetoPoint(
    int EvaluationIndex,
    string? CandidateId,
    bool IsPareto,
    bool IsBaseline,
    double ObjectiveX,
    double NegCriticalSpeedY,
    double? CriticalSpeedMps,
    double? MaxCavitationArea,
    string Label);

public sealed record ParetoProjection(
    IReadOnlyList<ParetoPoint> Points,
    IReadOnlyList<ParetoPoint> Frontier,
    string XAxisLabel,
    string YAxisLabel,
    bool HasCavitationAxis,
    string BasisNote,
    IReadOnlyList<string> TableTwinRows);

public sealed record ParallelAxis(string Id, string Label, double Min, double Max, string Unit);

public sealed record ParallelCoordsRow(
    int EvaluationIndex,
    string? CandidateId,
    bool IsPareto,
    bool IsBaseline,
    IReadOnlyList<double?> Values,
    IReadOnlyList<double?> Normalized);

public sealed record ParallelCoordsProjection(
    IReadOnlyList<ParallelAxis> Axes,
    IReadOnlyList<ParallelCoordsRow> Rows,
    IReadOnlyList<string> TableTwinRows);

/// <summary>
/// Builds RES-05 two-objective Pareto (Σ w_k D_k/D_k(x0) vs -V_cav,min) and Parallel Coordinates
/// projections plus accessible table twins directly from stored <see cref="OptimizationExperiment"/> facts.
/// </summary>
public static class OptimizationProjection
{
    public static ParetoProjection BuildPareto(OptimizationExperiment exp) =>
        BuildPareto(exp, unitPreferences: null);

    /// <summary><paramref name="sourceOf"/> gives the source of an accepted revision; a stated stiffness limit is shown beside the starting
    /// wing's own value, which is derived from it.</summary>
    public static ParetoProjection BuildPareto(OptimizationExperiment exp, UnitPreferences? unitPreferences, Func<string, byte[]?>? sourceOf = null)
    {
        ArgumentNullException.ThrowIfNull(exp);
        var prefs = unitPreferences ?? UnitPreferences.ScientificLegacy(Units.Metric);
        string speedUnit = Labels.SpeedUnit(prefs);
        var candByEval = exp.Candidates.ToDictionary(c => c.EvaluationIndex, c => c);
        var points = new List<ParetoPoint>();
        bool hasVc = false;

        foreach (var ev in exp.Evaluations)
        {
            if (!ev.Feasible || !ev.ObjectiveScalar.HasValue) continue;
            if (ev.MinCriticalSpeedMps.HasValue) hasVc = true;
            candByEval.TryGetValue(ev.EvaluationIndex, out var cand);
            double? shownVc = ev.MinCriticalSpeedMps is { } vcMps ? Labels.Speed(vcMps, prefs) : null;
            double negVc = shownVc is { } svc ? -svc : 0.0;
            string tag = ev.EvaluationIndex == 0
                ? "Baseline x0"
                : cand is not null ? $"Candidate #{ev.EvaluationIndex}" : $"Eval #{ev.EvaluationIndex}";
            points.Add(new ParetoPoint(
                EvaluationIndex: ev.EvaluationIndex,
                CandidateId: cand?.CandidateId,
                IsPareto: cand is not null,
                IsBaseline: ev.EvaluationIndex == 0,
                ObjectiveX: ev.ObjectiveScalar.Value,
                NegCriticalSpeedY: negVc,
                CriticalSpeedMps: ev.MinCriticalSpeedMps,
                MaxCavitationArea: ev.MaxCavitationArea,
                Label: tag));
        }

        var frontier = points.Where(p => p.IsPareto).OrderBy(p => p.ObjectiveX).ToArray();
        var twinRows = new List<string>
        {
            $"Eval | Role | Σ w_k f_k | -V_cav,min ({speedUnit}) | A_cav"
        };
        foreach (var p in points.OrderBy(pt => pt.ObjectiveX))
        {
            string role = p.IsBaseline ? "Baseline" : p.IsPareto ? "Pareto" : "Feasible";
            string vcStr = p.CriticalSpeedMps.HasValue ? p.NegCriticalSpeedY.ToString("0.00", CultureInfo.InvariantCulture) : "Unavailable";
            string acStr = p.MaxCavitationArea.HasValue ? p.MaxCavitationArea.Value.ToString("0.00e+0", CultureInfo.InvariantCulture) : "Unavailable";
            twinRows.Add($"#{p.EvaluationIndex} | {role} | {p.ObjectiveX.ToString("0.0000", CultureInfo.InvariantCulture)} | {vcStr} | {acStr}");
        }

        string xLabel = exp.Definition.Objectives.All(o => o.Metric == OptimizationRecords.MetricDragRatio)
            ? "Weighted drag ratio Σ w_k D_k / D_k(x0) (lower is less drag)"
            : "Weighted dimensionless objective Σ w_k f_k (lower is better)";
        string yLabel = hasVc
            ? $"−V_cav,min ({speedUnit} · lower is higher cavitation margin)"
            : "−V_cav,min (Unavailable — depth unset or Estimator tier)";
        string basis = exp.Definition.Tier == SweepRecords.TierEstimator
            ? OptimizationCopy.EstimatorEnvelopeNote
            : $"{OptimizationCopy.VlmEnvelopeNote} A_cav: {OptimizationCopy.CavitationAreaBasis}.";

        // A record of an older version can hold designs whose drag is the one at a single Ncrit.
        int oneNcrit = exp.Evaluations.Count(e => e.Feasible && e.PointMetrics.Any(p => p.CdNcrit2.HasValue != p.CdNcrit4.HasValue));
        if (oneNcrit > 0) basis = $"{OptimizationCopy.OneNcritStatement(oneNcrit)} {basis}";
        return new ParetoProjection(points, frontier, xLabel, yLabel, hasVc, $"{basis} {OptimizationCopy.ScreenStatement(exp, sourceOf)}", twinRows);
    }

    public static ParallelCoordsProjection BuildParallelCoords(OptimizationExperiment exp) =>
        BuildParallelCoords(exp, unitPreferences: null);

    public static ParallelCoordsProjection BuildParallelCoords(OptimizationExperiment exp, UnitPreferences? unitPreferences)
    {
        ArgumentNullException.ThrowIfNull(exp);
        var prefs = unitPreferences ?? UnitPreferences.ScientificLegacy(Units.Metric);
        string forceUnit = Labels.ForceUnit(prefs);
        string speedUnit = Labels.SpeedUnit(prefs);
        var feasible = exp.Evaluations.Where(e => e.Feasible && e.ObjectiveScalar.HasValue).ToList();
        var candByEval = exp.Candidates.ToDictionary(c => c.EvaluationIndex, c => c);

        var freeVarIndices = new List<int>();
        for (int i = 0; i < exp.Definition.Variables.Count; i++)
            if (!exp.Definition.Variables[i].Frozen) freeVarIndices.Add(i);

        var axes = new List<ParallelAxis>();
        foreach (int vi in freeVarIndices)
        {
            var v = exp.Definition.Variables[vi];
            axes.Add(new ParallelAxis(v.Id, v.Id, v.LowerBound, v.UpperBound, v.Channel == "twist" ? "deg" : "m"));
        }
        foreach (var op in exp.Definition.OperatingPoints)
        {
            var vals = feasible
                .Select(e => e.PointMetrics.FirstOrDefault(p => p.PointId == op.Id)?.DragN)
                .Where(v => v.HasValue)
                .Select(v => Labels.Force(v!.Value, prefs))
                .ToArray();
            double min = vals.Length > 0 ? vals.Min() : 0;
            double max = vals.Length > 0 ? vals.Max() : 1;
            axes.Add(new ParallelAxis($"drag:{op.Id}", $"{op.Id} Drag", min, max > min ? max : min + 1, forceUnit));
        }
        {
            var objs = feasible.Select(e => e.ObjectiveScalar!.Value).ToArray();
            double min = objs.Length > 0 ? objs.Min() : 0;
            double max = objs.Length > 0 ? objs.Max() : 1;
            axes.Add(new ParallelAxis("obj", "Objective", min, max > min ? max : min + 1, "ratio"));
        }
        {
            var vcs = feasible
                .Where(e => e.MinCriticalSpeedMps.HasValue)
                .Select(e => Labels.Speed(e.MinCriticalSpeedMps!.Value, prefs))
                .ToArray();
            double min = vcs.Length > 0 ? vcs.Min() : 0;
            double max = vcs.Length > 0 ? vcs.Max() : 1;
            axes.Add(new ParallelAxis("vcav", "V_cav,min", min, max > min ? max : min + 1, speedUnit));
        }

        var rows = new List<ParallelCoordsRow>(feasible.Count);
        var twin = new List<string> { "Eval | " + string.Join(" | ", axes.Select(a => a.Label)) };
        foreach (var ev in feasible)
        {
            var vals = new List<double?>(axes.Count);
            var norms = new List<double?>(axes.Count);
            int ax = 0;
            foreach (int vi in freeVarIndices)
            {
                double val = ev.Vector[vi];
                vals.Add(val);
                norms.Add(Norm(val, axes[ax].Min, axes[ax].Max));
                ax++;
            }
            foreach (var op in exp.Definition.OperatingPoints)
            {
                double? dragN = ev.PointMetrics.FirstOrDefault(p => p.PointId == op.Id)?.DragN;
                double? shownDrag = dragN.HasValue ? Labels.Force(dragN.Value, prefs) : null;
                vals.Add(shownDrag);
                norms.Add(shownDrag.HasValue ? Norm(shownDrag.Value, axes[ax].Min, axes[ax].Max) : null);
                ax++;
            }
            vals.Add(ev.ObjectiveScalar);
            norms.Add(ev.ObjectiveScalar.HasValue ? Norm(ev.ObjectiveScalar.Value, axes[ax].Min, axes[ax].Max) : null);
            ax++;
            double? shownVc = ev.MinCriticalSpeedMps.HasValue ? Labels.Speed(ev.MinCriticalSpeedMps.Value, prefs) : null;
            vals.Add(shownVc);
            norms.Add(shownVc.HasValue ? Norm(shownVc.Value, axes[ax].Min, axes[ax].Max) : null);

            candByEval.TryGetValue(ev.EvaluationIndex, out var cand);
            rows.Add(new ParallelCoordsRow(ev.EvaluationIndex, cand?.CandidateId, cand is not null, ev.EvaluationIndex == 0, vals, norms));
            twin.Add($"#{ev.EvaluationIndex} | " + string.Join(" | ", vals.Select(v => v.HasValue ? v.Value.ToString("G4", CultureInfo.InvariantCulture) : "—")));
        }

        return new ParallelCoordsProjection(axes, rows, twin);
    }

    public static string FormatCandidateProvenance(OptimizationCandidate candidate, UnitPreferences prefs)
    {
        ArgumentNullException.ThrowIfNull(candidate);
        if (candidate.MinCriticalSpeedMps is not { } vcMps || !double.IsFinite(vcMps))
            return candidate.ProvenanceSummary;
        string legacy = $"V_cav,min {vcMps.ToString("0.00", CultureInfo.InvariantCulture)} m/s";
        string formatted = $"V_cav,min {Labels.Speed(vcMps, prefs).ToString("0.00", CultureInfo.InvariantCulture)} {Labels.SpeedUnit(prefs)}";
        return candidate.ProvenanceSummary.Replace(legacy, formatted, StringComparison.Ordinal);
    }

    private static double Norm(double value, double min, double max) =>
        max > min ? Math.Clamp((value - min) / (max - min), 0.0, 1.0) : 0.5;
}
