using System.Globalization;
using CfdWorkbench.Analysis.CfdRun;
using CfdWorkbench.Core;
using CfdWorkbench.Core.CfdRun;

namespace CfdWorkbench.Analysis.Studio;

/// <summary>
/// The trim a run was asked for: a fixed angle (<see cref="Value"/> in degrees, rounded to the 0.01° a case keeps) or a held load
/// (<see cref="Value"/> in newtons, rounded to 0.1 N). Two runs are one compared point only under the same kind and the same value.
/// </summary>
public sealed record StudioStatedTrim(bool HeldLoad, double Value)
{
    public static StudioStatedTrim Angle(double degrees) => new(false, Math.Round(degrees, 2));

    public static StudioStatedTrim Load(double newtons) => new(true, Math.Round(newtons, 1));

    /// <summary>The trim a run states by itself: its own angle. The operating point keeps no load ("two routes to one angle are one case").</summary>
    public static IReadOnlyList<StudioStatedTrim> OwnAngle(CfdRunRecord run)
    {
        ArgumentNullException.ThrowIfNull(run);
        return [Angle(run.Op.AlphaDeg)];
    }

    /// <summary>
    /// The trims the studies stated for each run, by its run key: a case with a target load is a held load, any other case a fixed angle.
    /// A run no study holds states its own angle. One run can answer two statements (a typed angle and a load that solves to it).
    /// </summary>
    public static Func<CfdRunRecord, IReadOnlyList<StudioStatedTrim>> FromStudies(IEnumerable<StudioStudyRecord> studies)
    {
        ArgumentNullException.ThrowIfNull(studies);
        var byKey = new Dictionary<string, List<StudioStatedTrim>>(StringComparer.Ordinal);
        foreach (var c in studies.SelectMany(s => s.Definition.Cases))
        {
            var trim = c.Case.TargetLoadN is { } load ? Load(load) : Angle(c.AlphaDeg);
            if (!byKey.TryGetValue(c.RunKey, out var list)) byKey[c.RunKey] = list = [];
            if (!list.Contains(trim)) list.Add(trim);
        }
        return run => byKey.TryGetValue(run.RunKey, out var list) ? list : OwnAngle(run);
    }

    public string Label => HeldLoad ? StudioCompareCopy.TrimHeld(Value / GoalStateVersion.StandardGravity) : StudioCompareCopy.TrimAngle(Value);
}

/// <summary>
/// One revision's value at one compared point: a converged, intact wing run's window means and the whole wing's lift, or a gap with its
/// reason (never a number).
/// </summary>
public sealed record StudioCompareValue(string? RunId, double? AlphaDeg, double? Cl, double? Cd, string? Gap, double? LiftN = null)
{
    /// <summary>Lift over drag of the one run (its mean Cl over its mean Cd), never a mean of ratios; null for a gap.</summary>
    public double? LiftOverDrag => Gap is null && Cl is { } cl && Cd is { } cd && cd > 0 ? cl / cd : null;
}

/// <summary>
/// One compared operating point: a speed, a water temperature and a stated trim, with each revision's value there. <see cref="Flag"/> is set
/// when a held load's pair is not compared because a run's lift is off the load it holds.
/// </summary>
public sealed record StudioComparePoint(double SpeedKnots, double WaterTemperatureC, StudioStatedTrim Trim, StudioCompareValue A, StudioCompareValue B,
    string? Flag = null)
{
    public string Label => string.Create(CultureInfo.InvariantCulture, $"{SpeedKnots:0.#} kn, water {WaterTemperatureC:0.#} °C, {Trim.Label}");
}

/// <summary>
/// Item 28 (US-8b; Ruling 350 A a): two revisions compared by their converged 3D CFD runs. Derived from the run ledger on every read and
/// never stored. One chart holds both revisions, so both are drawn on the same axes (the locked scale).
/// </summary>
public sealed record StudioRevisionComparison(string LabelA, string LabelB, IReadOnlyList<StudioComparePoint> Points)
{
    /// <summary>True when at least one point has a converged result to draw (a flagged pair draws none).</summary>
    public bool AnyConverged => Points.Any(p => p.Flag is null && (p.A.Gap is null || p.B.Gap is null));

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
        // Segments break at a gap and where the trim or the water changes: a line joins only points of one statement in one water.
        var segments = new List<SweepSeriesSegment>();
        var run = new List<SweepPlotPoint>();
        var gaps = new List<SweepGapMarker>();
        void Close()
        {
            if (run.Count > 0) segments.Add(new SweepSeriesSegment([.. run]));
            run.Clear();
        }
        for (int i = 0; i < Points.Count; i++)
        {
            var p = Points[i];
            if (i > 0 && (p.Trim != Points[i - 1].Trim || p.WaterTemperatureC != Points[i - 1].WaterTemperatureC)) Close();
            var v = side(p);
            if (p.Flag is null && v.LiftOverDrag is { } ld)
            {
                run.Add(new SweepPlotPoint(i, p.SpeedKnots, ld, null, $"{label} {p.Label}"));
                continue;
            }
            Close();
            string reason = p.Flag ?? v.Gap ?? StudioStudyCopy.GapNotRun;
            gaps.Add(new SweepGapMarker(i, p.SpeedKnots, "STU-COMPARE-GAP", reason, $"{label} {p.Label}: {reason}"));
        }
        Close();
        return new SweepCurveSeries(id, label, 0, "", stroke, segments, [], [], gaps);
    }
}

/// <summary>Builds <see cref="StudioRevisionComparison"/> from the project's run ledger.</summary>
public static class StudioRevisionCompare
{
    /// <summary>How far a held-load run's 3D lift may be from its load before its pair is flagged (Ruling 350 A a, provisional).</summary>
    public const double LoadTolerance = 0.005;

    private readonly record struct PointKey(double Knots, double TemperatureC, StudioStatedTrim Trim);

    /// <summary>
    /// The wing runs of each revision's surface, one value per operating point, matched by speed, water and the stated trim (Ruling 350 A a).
    /// At a fixed angle a revision with a run at that speed and water only at another angle is a gap, "different angle". At a held load
    /// each revision's own angle is kept beside its numbers, and a pair whose run's lift is off its load by more than
    /// <see cref="LoadTolerance"/> is flagged, not compared. <paramref name="trimsOf"/> gives each run's stated trims
    /// (<see cref="StudioStatedTrim.FromStudies"/>); without it every run states its own angle.
    /// </summary>
    public static StudioRevisionComparison Of(CfdLedger ledger, string labelA, string surfaceHashA, string labelB, string surfaceHashB,
        Func<CfdRunRecord, IReadOnlyList<StudioStatedTrim>>? trimsOf = null)
    {
        ArgumentNullException.ThrowIfNull(ledger);
        trimsOf ??= StudioStatedTrim.OwnAngle;
        var a = Side(ledger, surfaceHashA, trimsOf);
        var b = Side(ledger, surfaceHashB, trimsOf);
        var points = a.Keys.Union(b.Keys)
            .OrderBy(k => k.Trim.HeldLoad).ThenBy(k => k.Trim.Value).ThenBy(k => k.TemperatureC).ThenBy(k => k.Knots)
            .Select(k =>
            {
                var va = a.GetValueOrDefault(k) ?? Missing(a, k);
                var vb = b.GetValueOrDefault(k) ?? Missing(b, k);
                return new StudioComparePoint(k.Knots, k.TemperatureC, k.Trim, va, vb, LoadFlag(k.Trim, (labelA, va), (labelB, vb)));
            })
            .ToArray();
        return new StudioRevisionComparison(labelA, labelB, points);
    }

    /// <summary>The whole wing's lift from a wing run's Cl: the half model's force is referenced to half of S_ref, so Cl times q times S_ref.</summary>
    public static double WingLiftN(CfdRunRecord run, double cl)
    {
        ArgumentNullException.ThrowIfNull(run);
        return cl * 0.5 * run.Water.Rho * run.Op.Speed * run.Op.Speed * run.Reference.SRef;
    }

    private static StudioCompareValue Missing(Dictionary<PointKey, StudioCompareValue> side, PointKey key) =>
        new(null, null, null, null,
            !key.Trim.HeldLoad && side.Keys.Any(k => !k.Trim.HeldLoad && k.Knots == key.Knots && k.TemperatureC == key.TemperatureC)
                ? StudioCompareCopy.GapDifferentAngle
                : StudioStudyCopy.GapNotRun);

    private static string? LoadFlag(StudioStatedTrim trim, params (string Label, StudioCompareValue Value)[] sides)
    {
        if (!trim.HeldLoad || trim.Value <= 0) return null;
        var off = sides.Where(s => s.Value is { Gap: null, LiftN: { } lift } && Math.Abs(lift - trim.Value) / trim.Value > LoadTolerance)
            .Select(s => (s.Label, Percent: 100 * (s.Value.LiftN!.Value - trim.Value) / trim.Value))
            .ToArray();
        return off.Length == 0 ? null : StudioCompareCopy.LoadMissed(off);
    }

    private static Dictionary<PointKey, StudioCompareValue> Side(CfdLedger ledger, string surfaceHash,
        Func<CfdRunRecord, IReadOnlyList<StudioStatedTrim>> trimsOf)
    {
        var values = new Dictionary<PointKey, StudioCompareValue>();
        // The ledger is appended in order: a later run replaces an earlier one, except that a run without a result never hides a converged one.
        foreach (var stored in ledger.Runs)
        {
            var run = stored.Run;
            if (run.Section is not null || !string.Equals(run.Inputs.SurfaceHash, surfaceHash, StringComparison.Ordinal)) continue;
            var value = ValueOf(stored);
            foreach (var trim in trimsOf(run))
            {
                var key = new PointKey(Math.Round(run.Op.Speed / DisciplinePresets.KnotsToMps, 1), Math.Round(run.Water.TemperatureC, 1), trim);
                if (value.Gap is not null && values.TryGetValue(key, out var held) && held.Gap is null) continue;
                values[key] = value;
            }
        }
        return values;
    }

    private static StudioCompareValue ValueOf(StoredCfdRun stored)
    {
        var run = stored.Run;
        bool intact = stored.Integrity == CfdRecordIntegrity.Intact;
        if (CfdRunProjection.ConvergedLabel(run, intact) is not null && run.ResidualSummary is { } r)
            return new StudioCompareValue(run.RunId, run.Op.AlphaDeg, r.ClWindowMean, r.CdWindowMean, null, WingLiftN(run, r.ClWindowMean));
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

/// <summary>The compare's words (DESIGN.md COPY-1330 to COPY-1333 and COPY-1353 to COPY-1356; the gap prefix is COPY-1334).</summary>
public static class StudioCompareCopy
{
    public const string GapEnded = "ended without a result"; // COPY-1330

    /// <summary>A fixed angle the other revision ran at this speed and water only at another angle (Ruling 350 A a).</summary>
    public const string GapDifferentAngle = "different angle"; // COPY-1353

    public static string ChartTitle(string a, string b) => $"Lift over drag by speed, {a} and {b}"; // COPY-1331

    public static string ChartNote(string a, string b) =>
        $"Only 3D CFD results that passed their checks, {a} and {b} on the same axes. A speed without one is a gap with its reason."; // COPY-1332

    public static string NoConverged(string a, string b) =>
        $"Neither {a} nor {b} has a 3D CFD result that passed its checks yet. Solve each revision, then compare."; // COPY-1333

    /// <summary>A held-load pair not compared: whose 3D lift is off the load, and by how much.</summary>
    public static string LoadMissed(IEnumerable<(string Label, double Percent)> off) => // COPY-1354
        "not compared: " + string.Join(" and ", off.Select(o => string.Create(CultureInfo.InvariantCulture, $"{o.Label} lift is {o.Percent:+0.0;-0.0} % off the load"))) +
        string.Create(CultureInfo.InvariantCulture, $", more than {StudioRevisionCompare.LoadTolerance * 100:0.0} %");

    public static string TrimAngle(double degrees) => string.Create(CultureInfo.InvariantCulture, $"at {degrees:0.00}°"); // COPY-1355

    public static string TrimHeld(double kilograms) => string.Create(CultureInfo.InvariantCulture, $"holding {kilograms:0.#} kg"); // COPY-1356

    /// <summary>One revision's value at a point as the table shows it: the numbers, or the gap's reason.</summary>
    public static string Value(StudioCompareValue v) => v.Gap is { } gap
        ? StudioTableTwin.NoResult + gap
        : string.Create(CultureInfo.InvariantCulture, $"Cl {v.Cl:0.000}, Cd {v.Cd:0.0000}, L/D {v.LiftOverDrag:0.0} at {v.AlphaDeg:0.00}°");
}
