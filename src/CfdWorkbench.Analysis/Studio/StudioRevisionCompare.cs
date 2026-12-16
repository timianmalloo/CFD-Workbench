using System.Globalization;
using CfdWorkbench.Analysis.CfdRun;
using CfdWorkbench.Core;
using CfdWorkbench.Core.CfdRun;

namespace CfdWorkbench.Analysis.Studio;

/// <summary>One revision's value at one compared point: a converged, intact wing run's window means, or a gap with its reason (never a number).</summary>
public sealed record StudioCompareValue(string? RunId, double? AlphaDeg, double? Cl, double? Cd, string? Gap)
{
    /// <summary>Lift over drag of the one run (its mean Cl over its mean Cd), never a mean of ratios; null for a gap.</summary>
    public double? LiftOverDrag => Gap is null && Cl is { } cl && Cd is { } cd && cd > 0 ? cl / cd : null;
}

/// <summary>One compared operating point: a speed and a water temperature, with each revision's value there.</summary>
public sealed record StudioComparePoint(double SpeedKnots, double WaterTemperatureC, StudioCompareValue A, StudioCompareValue B)
{
    public string Label => string.Create(CultureInfo.InvariantCulture, $"{SpeedKnots:0.#} kn, water {WaterTemperatureC:0.#} °C");
}

/// <summary>
/// Item 28 (US-8b): two revisions compared by their converged 3D CFD runs. Derived from the run ledger on every read and never stored.
/// One chart holds both revisions, so both are drawn on the same axes (the locked scale).
/// </summary>
public sealed record StudioRevisionComparison(string LabelA, string LabelB, IReadOnlyList<StudioComparePoint> Points)
{
    /// <summary>True when at least one point of either revision has a converged result to draw.</summary>
    public bool AnyConverged => Points.Any(p => p.A.Gap is null || p.B.Gap is null);

    /// <summary>The chart: lift over drag against speed, one series per revision, a gap marker (with its reason) where a revision has no result.</summary>
    public SweepChartData Chart()
    {
        string note = StudioCompareCopy.ChartNote(LabelA, LabelB);
        return new SweepChartData(SweepCurveMetric.LdWing, SweepXAxis.Speed, StudioCompareCopy.ChartTitle(LabelA, LabelB), note,
            "Speed (kn)", "L/D", AnyConverged ? null : StudioCompareCopy.NoConverged(LabelA, LabelB),
            [Series("a", LabelA, 0, p => p.A), Series("b", LabelB, 1, p => p.B)], [], null);
    }

    private SweepCurveSeries Series(string id, string label, int stroke, Func<StudioComparePoint, StudioCompareValue> side)
    {
        // Segments break at a gap: a line is never drawn across a point that has no result.
        var segments = new List<SweepSeriesSegment>();
        var run = new List<SweepPlotPoint>();
        var gaps = new List<SweepGapMarker>();
        for (int i = 0; i < Points.Count; i++)
        {
            var p = Points[i];
            var v = side(p);
            if (v.LiftOverDrag is { } ld)
            {
                run.Add(new SweepPlotPoint(i, p.SpeedKnots, ld, null, $"{label} {p.Label}"));
                continue;
            }
            if (run.Count > 0) { segments.Add(new SweepSeriesSegment([.. run])); run.Clear(); }
            string reason = v.Gap ?? StudioStudyCopy.GapNotRun;
            gaps.Add(new SweepGapMarker(i, p.SpeedKnots, "STU-COMPARE-GAP", reason, $"{label} {p.Label}: {reason}"));
        }
        if (run.Count > 0) segments.Add(new SweepSeriesSegment([.. run]));
        return new SweepCurveSeries(id, label, 0, "", stroke, segments, [], [], gaps);
    }
}

/// <summary>Builds <see cref="StudioRevisionComparison"/> from the project's run ledger.</summary>
public static class StudioRevisionCompare
{
    private readonly record struct PointKey(double Knots, double TemperatureC);

    /// <summary>
    /// The wing runs of each revision's surface, one value per operating point, ordered by speed then water temperature.
    /// A point is matched by speed and water temperature, not by angle: a held-load solve finds its own angle per wing, which the
    /// table shows beside each value.
    /// </summary>
    // assume: two wings are compared at the same speed and water, each at its own angle (a decision request to the Owner confirms it).
    // If false, a fixed-angle compare is wanted, and a revision with two angles at one speed shows only its newest converged run here.
    public static StudioRevisionComparison Of(CfdLedger ledger, string labelA, string surfaceHashA, string labelB, string surfaceHashB)
    {
        ArgumentNullException.ThrowIfNull(ledger);
        var a = Side(ledger, surfaceHashA);
        var b = Side(ledger, surfaceHashB);
        var notRun = new StudioCompareValue(null, null, null, null, StudioStudyCopy.GapNotRun);
        var points = a.Keys.Union(b.Keys).OrderBy(k => k.Knots).ThenBy(k => k.TemperatureC)
            .Select(k => new StudioComparePoint(k.Knots, k.TemperatureC, a.GetValueOrDefault(k) ?? notRun, b.GetValueOrDefault(k) ?? notRun))
            .ToArray();
        return new StudioRevisionComparison(labelA, labelB, points);
    }

    private static Dictionary<PointKey, StudioCompareValue> Side(CfdLedger ledger, string surfaceHash)
    {
        var values = new Dictionary<PointKey, StudioCompareValue>();
        // The ledger is appended in order: a later run replaces an earlier one, except that a run without a result never hides a converged one.
        foreach (var stored in ledger.Runs)
        {
            var run = stored.Run;
            if (run.Section is not null || !string.Equals(run.Inputs.SurfaceHash, surfaceHash, StringComparison.Ordinal)) continue;
            var key = new PointKey(Math.Round(run.Op.Speed / DisciplinePresets.KnotsToMps, 1), Math.Round(run.Water.TemperatureC, 1));
            var value = ValueOf(stored);
            if (value.Gap is not null && values.TryGetValue(key, out var held) && held.Gap is null) continue;
            values[key] = value;
        }
        return values;
    }

    private static StudioCompareValue ValueOf(StoredCfdRun stored)
    {
        var run = stored.Run;
        bool intact = stored.Integrity == CfdRecordIntegrity.Intact;
        if (CfdRunProjection.ConvergedLabel(run, intact) is not null && run.ResidualSummary is { } r)
            return new StudioCompareValue(run.RunId, run.Op.AlphaDeg, r.ClWindowMean, r.CdWindowMean, null);
        string gap = !intact
            ? StudioStudyCopy.GapDamaged
            : run.CurrentState switch
            {
                CfdRunState.Completed or CfdRunState.CompletedResidualNotMet => StudioStudyCopy.GapNotConverged,
                CfdRunState.Failed or CfdRunState.Cancelled or CfdRunState.Unsupported => StudioCompareCopy.GapEnded,
                _ => StudioStudyCopy.GapRunning
            };
        return new StudioCompareValue(run.RunId, run.Op.AlphaDeg, null, null, gap);
    }
}

/// <summary>The compare's words (DESIGN.md COPY-1330 to COPY-1333; the gap prefix is COPY-1334).</summary>
public static class StudioCompareCopy
{
    public const string GapEnded = "ended without a result"; // COPY-1330

    public static string ChartTitle(string a, string b) => $"Lift over drag by speed, {a} and {b}"; // COPY-1331

    public static string ChartNote(string a, string b) =>
        $"Only 3D CFD results that passed their checks, {a} and {b} on the same axes. A speed without one is a gap with its reason."; // COPY-1332

    public static string NoConverged(string a, string b) =>
        $"Neither {a} nor {b} has a 3D CFD result that passed its checks yet. Solve each revision, then compare."; // COPY-1333

    /// <summary>One revision's value at a point as the table shows it: the numbers, or the gap's reason.</summary>
    public static string Value(StudioCompareValue v) => v.Gap is { } gap
        ? StudioTableTwin.NoResult + gap
        : string.Create(CultureInfo.InvariantCulture, $"Cl {v.Cl:0.000}, Cd {v.Cd:0.0000}, L/D {v.LiftOverDrag:0.0} at {v.AlphaDeg:0.00}°");
}
