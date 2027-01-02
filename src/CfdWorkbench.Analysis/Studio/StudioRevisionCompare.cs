using System.Globalization;
using CfdWorkbench.Analysis.CfdRun;
using CfdWorkbench.Core;
using CfdWorkbench.Core.CfdRun;
using CfdWorkbench.Core.Studio;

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

    /// <summary>
    /// Study trims, plus the held load or angle a confirmed single setup states for a run it matches unambiguously
    /// (FR-178). A match is a turn's run id, or an accepted id with exactly one run at that point. Speed and water
    /// must agree. A fixed angle must also agree with the angle the run reached. A load does not: the angle is what
    /// the solve found. Several runs at one accepted id and point are ambiguous, so none of them inherits a load.
    /// A run with no linked setup keeps its own angle.
    /// </summary>
    public static StudioTrimSources FromStudiesAndConfirmedSetups(
        IEnumerable<StudioStudyRecord> studies,
        IEnumerable<SimReqVersionRecord> simReqs,
        IEnumerable<StudioTurnRecord> turns,
        IEnumerable<CfdRunRecord> runs)
    {
        ArgumentNullException.ThrowIfNull(studies);
        ArgumentNullException.ThrowIfNull(simReqs);
        ArgumentNullException.ThrowIfNull(turns);
        ArgumentNullException.ThrowIfNull(runs);
        var study = FromStudies(studies);
        var runList = runs.ToArray();
        var turnList = turns.ToArray();
        var byRun = new Dictionary<string, List<StudioStatedTrim>>(StringComparer.Ordinal);
        var ambiguous = new HashSet<string>(StringComparer.Ordinal);

        foreach (var record in simReqs)
        {
            if (!record.ConfirmedByUser) continue;
            var parsed = SimReqParser.Parse(StudioRecords.JoinChunks(record.DslLines));
            if (!parsed.IsValid || parsed.Document is not { } doc) continue;
            var water = StudioSolvePlan.TryWater(doc.Physics.WaterKind, doc.Physics.WaterTemp);
            if (water is null) continue;
            var linked = turnList.Where(t => t.SimReqId == record.SimReqId).ToArray();
            foreach (var scenario in doc.Scenarios)
            {
                if (!TryScenarioTrim(scenario, out var trim)) continue;
                if (!scenario.Speed.TryToMps(out double mps)) continue;
                double knots = StudioRevisionCompare.Match(mps / DisciplinePresets.KnotsToMps, 2);
                double temp = StudioRevisionCompare.Match(water.TemperatureC, 2);
                double salt = StudioRevisionCompare.Match(water.SalinityGPerKg, 3);

                bool SamePoint(CfdRunRecord run) =>
                    StudioRevisionCompare.Match(run.Op.Speed / DisciplinePresets.KnotsToMps, 2) == knots
                    && StudioRevisionCompare.Match(run.Water.TemperatureC, 2) == temp
                    && StudioRevisionCompare.Match(run.Water.SalinityGPerKg, 3) == salt
                    && (trim.HeldLoad || StudioRevisionCompare.Match(run.Op.AlphaDeg, 2) == StudioRevisionCompare.Match(trim.Value, 2));

                var named = linked.Where(t => t.RunId is not null).ToArray();
                if (named.Length > 0)
                {
                    foreach (var turn in named)
                    {
                        var run = runList.FirstOrDefault(r => r.RunId == turn.RunId);
                        if (run is null || !SamePoint(run)) continue;
                        if ((turn.AcceptedId is not null && !string.Equals(turn.AcceptedId, run.Inputs.AcceptedId, StringComparison.Ordinal))
                            || (turn.SurfaceHash is not null && !string.Equals(turn.SurfaceHash, run.Inputs.SurfaceHash, StringComparison.Ordinal)))
                        {
                            ambiguous.Add(run.RunId);
                            continue;
                        }
                        AddTrim(byRun, run.RunId, trim);
                    }
                    continue;
                }

                foreach (var turn in linked.Where(t => t.RunId is null && t.AcceptedId is not null))
                {
                    var fits = runList.Where(r =>
                        string.Equals(r.Inputs.AcceptedId, turn.AcceptedId, StringComparison.Ordinal)
                        && (turn.SurfaceHash is null || string.Equals(turn.SurfaceHash, r.Inputs.SurfaceHash, StringComparison.Ordinal))
                        && SamePoint(r)).ToArray();
                    if (fits.Length == 1) AddTrim(byRun, fits[0].RunId, trim);
                    else if (fits.Length > 1)
                        foreach (var run in fits) ambiguous.Add(run.RunId);
                }
            }
        }

        foreach (string id in ambiguous) byRun.Remove(id);
        Func<CfdRunRecord, IReadOnlyList<StudioStatedTrim>> trimsOf = run =>
        {
            var list = study(run).ToList();
            if (!ambiguous.Contains(run.RunId) && byRun.TryGetValue(run.RunId, out var extra))
                foreach (var trim in extra)
                    if (!list.Contains(trim)) list.Add(trim);
            return list;
        };
        return new StudioTrimSources(trimsOf, ambiguous);
    }

    private static bool TryScenarioTrim(SimReqScenarioPoint scenario, out StudioStatedTrim trim)
    {
        if (scenario.TrimKind == "hold_load")
        {
            double newtons = scenario.TrimValue.Unit == "N"
                ? scenario.TrimValue.Value
                : scenario.TrimValue.Value * GoalStateVersion.StandardGravity;
            trim = Load(newtons);
            return double.IsFinite(newtons) && newtons > 0;
        }
        if (scenario.TrimKind == "fixed_alpha")
        {
            trim = Angle(scenario.TrimValue.Value);
            return double.IsFinite(scenario.TrimValue.Value);
        }
        trim = Angle(0);
        return false;
    }

    private static void AddTrim(Dictionary<string, List<StudioStatedTrim>> byRun, string runId, StudioStatedTrim trim)
    {
        if (!byRun.TryGetValue(runId, out var list)) byRun[runId] = list = [];
        if (!list.Contains(trim)) list.Add(trim);
    }

    public string Label => HeldLoad ? StudioCompareCopy.TrimHeld(Value / GoalStateVersion.StandardGravity) : StudioCompareCopy.TrimAngle(Value);
}

/// <summary>The trims each run states, and the runs whose setup link was not unique (FR-178).</summary>
public sealed record StudioTrimSources(
    Func<CfdRunRecord, IReadOnlyList<StudioStatedTrim>> TrimsOf,
    IReadOnlySet<string> AmbiguousRunIds);

/// <summary>
/// One revision's value at one compared point: a converged, intact wing run's window means and the whole wing's lift, or a gap with its
/// reason (never a number).
/// </summary>
public sealed record StudioCompareValue(string? RunId, double? AlphaDeg, double? Cl, double? Cd, string? Gap, double? LiftN = null,
    double? DepthMeters = null, double? DisplayKnots = null, double? DisplayCelsius = null, string Caveat = "")
{
    /// <summary>Lift over drag of the one run (its mean Cl over its mean Cd), never a mean of ratios; null for a gap.</summary>
    public double? LiftOverDrag => Gap is null && Cl is { } cl && Cd is { } cd && cd > 0 ? cl / cd : null;
}

/// <summary>
/// One compared operating point: a speed, a water (temperature and salinity) and a stated trim, with each revision's value there.
/// <see cref="Flag"/> is set when the pair is not compared: a run's lift is off the load it holds, or a meshed wing is too far from its drawing.
/// Speed and temperature on the record are the match values. The label rounds them for reading. Depth is provenance only:
/// the half-wing solve does not use it, so it is not part of the match.
/// </summary>
public sealed record StudioComparePoint(double SpeedKnots, double WaterTemperatureC, StudioStatedTrim Trim, StudioCompareValue A, StudioCompareValue B,
    string? Flag = null, double SalinityGPerKg = 0, double DisplayKnots = 0, double DisplayCelsius = 0, double? DepthMeters = null, string? Note = null)
{
    /// <summary>Zero when the two revisions are not both a result at this point (unlike water, a gap, or a flagged load). Otherwise B minus A.</summary>
    public double ComputedDelta =>
        Flag is null && A.Gap is null && B.Gap is null && A.LiftOverDrag is { } ldA && B.LiftOverDrag is { } ldB ? ldB - ldA : 0;

    public string Label => string.Create(CultureInfo.InvariantCulture,
        $"{DisplayKnots:0.#} kn, {StudioCompareCopy.WaterName(SalinityGPerKg)} water {DisplayCelsius:0.#} °C, {Trim.Label}, {StudioCompareCopy.DepthUnused(DepthMeters)}")
        + (Note is null ? "" : ", " + Note);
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
            if (i > 0 && (p.Trim != Points[i - 1].Trim || p.WaterTemperatureC != Points[i - 1].WaterTemperatureC || p.SalinityGPerKg != Points[i - 1].SalinityGPerKg)) Close();
            var v = side(p);
            if (p.Flag is null && v.LiftOverDrag is { } ld)
            {
                run.Add(new SweepPlotPoint(i, p.SpeedKnots, ld, null, $"{label} {p.Label}", v.Caveat));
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

    /// <summary>Match speed to 0.01 kn. The label still shows 0.1 kn, so two near speeds can share a label and stay two points.</summary>
    internal static double Match(double value, int decimals) => Math.Round(value, decimals, MidpointRounding.AwayFromZero);

    private readonly record struct PointKey(double Knots, double TemperatureC, double SalinityGPerKg, StudioStatedTrim Trim);

    /// <summary>
    /// The wing runs of each revision's surface, one value per operating point, matched by speed, water and the stated trim (Ruling 350 A a).
    /// At a fixed angle a revision with a run at that speed and water only at another angle is a gap, "different angle". At a held load
    /// each revision's own angle is kept beside its numbers, and a pair whose run's lift is off its load by more than
    /// <see cref="LoadTolerance"/> is flagged, not compared. <paramref name="trimsOf"/> gives each run's stated trims
    /// (<see cref="StudioStatedTrim.FromStudies"/>); without it every run states its own angle.
    /// </summary>
    public static StudioRevisionComparison Of(CfdLedger ledger, string labelA, string surfaceHashA, string labelB, string surfaceHashB,
        Func<CfdRunRecord, IReadOnlyList<StudioStatedTrim>>? trimsOf = null, IReadOnlySet<string>? ambiguousRunIds = null, AuthoringSession? session = null)
    {
        ArgumentNullException.ThrowIfNull(ledger);
        trimsOf ??= StudioStatedTrim.OwnAngle;
        var ambiguous = ambiguousRunIds ?? new HashSet<string>(StringComparer.Ordinal);
        var a = Side(ledger, surfaceHashA, trimsOf);
        var b = Side(ledger, surfaceHashB, trimsOf);
        var points = a.Keys.Union(b.Keys)
            .OrderBy(k => k.Trim.HeldLoad).ThenBy(k => k.Trim.Value).ThenBy(k => k.SalinityGPerKg).ThenBy(k => k.TemperatureC).ThenBy(k => k.Knots)
            .Select(k =>
            {
                var va = a.GetValueOrDefault(k) ?? Missing(a, k);
                var vb = b.GetValueOrDefault(k) ?? Missing(b, k);
                bool unclear = (va.RunId is { } idA && ambiguous.Contains(idA)) || (vb.RunId is { } idB && ambiguous.Contains(idB));
                double? depth = va.DepthMeters ?? vb.DepthMeters;
                return new StudioComparePoint(k.Knots, k.TemperatureC, k.Trim, va, vb, LoadFlag(k.Trim, (labelA, va), (labelB, vb)) ?? ShapeFlag(ledger, session, (labelA, surfaceHashA, va), (labelB, surfaceHashB, vb)),
                    k.SalinityGPerKg, va.DisplayKnots ?? vb.DisplayKnots ?? k.Knots, va.DisplayCelsius ?? vb.DisplayCelsius ?? k.TemperatureC,
                    depth, NoteOf(unclear, (labelA, va), (labelB, vb)));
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

    /// <summary>What stands beside the pair: a setup that is not unique, and each side's own "not proven for this class" or lean (Ruling 457 D2).</summary>
    private static string? NoteOf(bool unclear, params (string Label, StudioCompareValue Value)[] sides)
    {
        string[] notes = [.. unclear ? [StudioCompareCopy.AmbiguousSetup] : Array.Empty<string>(), .. sides.Where(s => s.Value.Caveat.Length > 0).Select(s => s.Label + s.Value.Caveat.Replace(" · ", " ", StringComparison.Ordinal))];
        return notes.Length == 0 ? null : string.Join(", ", notes);
    }

    private static StudioCompareValue Missing(Dictionary<PointKey, StudioCompareValue> side, PointKey key)
    {
        bool differentWater = side.Keys.Any(k => k.Knots == key.Knots && k.TemperatureC == key.TemperatureC && k.Trim == key.Trim && k.SalinityGPerKg != key.SalinityGPerKg);
        bool differentAngle = !key.Trim.HeldLoad && side.Keys.Any(k => !k.Trim.HeldLoad && k.Knots == key.Knots && k.TemperatureC == key.TemperatureC && k.SalinityGPerKg == key.SalinityGPerKg);
        string gap = differentWater ? StudioCompareCopy.GapDifferentWater : differentAngle ? StudioCompareCopy.GapDifferentAngle : StudioStudyCopy.GapNotRun;
        return new(null, null, null, null, gap);
    }

    private static string? LoadFlag(StudioStatedTrim trim, params (string Label, StudioCompareValue Value)[] sides)
    {
        if (!trim.HeldLoad || trim.Value <= 0) return null;
        // The load is stated to 0.1 N, so the lift is read to that same place before the 0.5 % test.
        // 1,005.0 N on 1,000 N is exactly 0.5 % and is not flagged. 1,005.1 N is.
        var off = sides.Where(s => s.Value is { Gap: null, LiftN: { } lift }
            && Math.Abs(Math.Round(lift, 1, MidpointRounding.AwayFromZero) - trim.Value) / trim.Value > LoadTolerance)
            .Select(s => (s.Label, Percent: 100 * (s.Value.LiftN!.Value - trim.Value) / trim.Value))
            .ToArray();
        return off.Length == 0 ? null : StudioCompareCopy.LoadMissed(off);
    }

    /// <summary>Two wings whose meshed shapes are not their drawings are not compared (FR-200, Ruling 436); a revision against itself is one wing.</summary>
    private static string? ShapeFlag(CfdLedger ledger, AuthoringSession? session, (string Label, string Surface, StudioCompareValue Value) a, (string Label, string Surface, StudioCompareValue Value) b)
    {
        if (a.Surface == b.Surface || a.Value is not { Gap: null, RunId: { } first } || b.Value is not { Gap: null, RunId: { } second }) return null;
        CfdShapeDeviation? Shape(string id) => CfdRunShape.Of(ledger.Runs.Last(r => r.Run.RunId == id).Run, session).Shape;
        return WingShapeRule.ComparisonRefusal((a.Label, Shape(first)), (b.Label, Shape(second)));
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
            double knots = Match(run.Op.Speed / DisciplinePresets.KnotsToMps, 2);
            double temp = Match(run.Water.TemperatureC, 2);
            double salt = Match(run.Water.SalinityGPerKg, 3);
            var value = ValueOf(stored) with
            {
                DisplayKnots = Match(run.Op.Speed / DisciplinePresets.KnotsToMps, 1),
                DisplayCelsius = Match(run.Water.TemperatureC, 1)
            };
            foreach (var trim in trimsOf(run))
            {
                var key = new PointKey(knots, temp, salt, trim);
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
            return new StudioCompareValue(run.RunId, run.Op.AlphaDeg, r.ClWindowMean, r.CdWindowMean, null, WingLiftN(run, r.ClWindowMean), run.Op.HRef, Caveat: MeshCardCopy.Clause(run));
        string gap = !intact
            ? StudioStudyCopy.GapDamaged
            : run.CurrentState switch
            {
                CfdRunState.Completed or CfdRunState.CompletedResidualNotMet => StudioStudyCopy.GapNotConverged,
                CfdRunState.Failed or CfdRunState.Cancelled or CfdRunState.Unsupported => StudioCompareCopy.GapEnded,
                _ => StudioStudyCopy.GapRunning
            };
        return new StudioCompareValue(run.RunId, run.Op.AlphaDeg, null, null, gap, DepthMeters: run.Op.HRef);
    }
}

/// <summary>The compare's words (DESIGN.md COPY-1330 to COPY-1333 and COPY-1353 to COPY-1356; the gap prefix is COPY-1334).</summary>
public static class StudioCompareCopy
{
    public const string GapEnded = "ended without a result"; // COPY-1330

    /// <summary>A fixed angle the other revision ran at this speed and water only at another angle (Ruling 350 A a).</summary>
    public const string GapDifferentAngle = "different angle"; // COPY-1353

    /// <summary>The other revision ran this speed and trim in other water (fresh and salt are not one point).</summary>
    public const string GapDifferentWater = "different water";

    /// <summary>A confirmed setup could belong to more than one run, so no load was taken from it.</summary>
    public const string AmbiguousSetup = "saved setup is not unique";

    /// <summary>Fresh, salt, or the salinity in grams per kilogram when it is neither.</summary>
    public static string WaterName(double salinityGPerKg)
    {
        if (salinityGPerKg <= 0.05) return "fresh";
        if (Math.Abs(salinityGPerKg - OperatingPoints.SaltSalinityGPerKg) <= 0.05) return "salt";
        return string.Create(CultureInfo.InvariantCulture, $"{salinityGPerKg:0.###} g/kg");
    }

    /// <summary>Half-wing reference depth is recorded and is not an input of this solve.</summary>
    public static string DepthUnused(double? meters) => meters is { } depth
        ? string.Create(CultureInfo.InvariantCulture, $"depth {depth:0.00} m, not used by the half wing solve")
        : "depth not set, not used by the half wing solve";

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
