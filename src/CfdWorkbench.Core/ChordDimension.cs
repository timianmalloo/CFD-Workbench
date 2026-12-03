namespace CfdWorkbench.Core;

public sealed record DimensionReport(string Dimension, double TypedMeters, string Rule, double FitResidualMeters,
    double ToleranceMeters, double DeviationFromLinearMeters, double PlanformShiftMeters, bool FitAboveLimit);

public sealed record DimensionOutcome(string AcceptedId, DimensionReport Report);

/// <summary>
/// Work the current thread's chord solves and Notebook candidate rebuilds did, counted on the normal path so a rebuild's
/// cost is a deterministic number rather than an estimate. <see cref="Start"/> begins a fresh count; thread-static, so
/// concurrent rebuilds never mix.
/// </summary>
internal sealed class RebuildWork
{
    [ThreadStatic] private static RebuildWork? current;

    internal static RebuildWork Current => current ??= new();

    internal static RebuildWork Start() => current = new();

    /// <summary>Candidate planforms built (one recipe seed each).</summary>
    internal int Builds;

    /// <summary><c>FoilSource.Parse</c> calls made by the rebuild and the chord solve.</summary>
    internal int Parses;

    /// <summary>Times a seed's rails were sampled for a fit (spline basis rows and rail ordinates).</summary>
    internal int RailSamplings;

    /// <summary>Chord patches: one constrained fit of each rail, written and re-parsed.</summary>
    internal int Patches;

    /// <summary><c>Geometry.Assess</c> calls.</summary>
    internal int Assessments;

    /// <summary><c>WingEstimates.From</c> calls (each parses its source once more).</summary>
    internal int AreaEstimates;
}

public static class ChordDimension
{
    public const string RootFlat = "chord-blend-rootflat/1";
    public const string Linear = "chord-blend-linear/1";

    /// <summary>Model/join tolerance. A fit above this is accepted with a warning (Ruling 56, DR-12).</summary>
    internal const double FitToleranceMeters = 10e-6;

    /// <summary>Fixed-point steps that move the corner chord until the flat tip edge is the typed tip chord (Ruling 280).</summary>
    private const int FlatSteps = 8;

    /// <summary>The flat tip edge meets the typed tip chord within this (far below the 0.01 mm display precision).</summary>
    internal const double FlatToleranceMeters = 1e-7;

    /// <summary>
    /// <c>root-chord</c> and <c>corner-chord</c> scale the authored rails so that chord is the typed length.
    /// <c>tip-chord</c> is the real tip chord, the flat tip edge of the rounded outline (Ruling 280): with sharp corners it
    /// is the corner chord; with rounded corners the corner chord is solved so the flat edge is the typed length, and under
    /// Round tip the flat edge is set by the rule, so typing it is refused (<c>DSL-LOCK</c>).
    /// </summary>
    public static (DimensionReport Report, byte[] Patched) Evaluate(byte[] source, DimensionCommand command)
    {
        RebuildWork.Current.Parses++;
        var parsed = FoilSource.Parse(source);
        Guard.Require(parsed.IsParsed && parsed.Definition is { Kind: "foil" }, parsed.IsParsed ? "DSL-TARGET" : parsed.Diagnostics[0].Code);
        var definition = parsed.Definition!;
        Guard.Require(command.Name is "root-chord" or "tip-chord" or "corner-chord", "DSL-TARGET");
        if (command.Name != "root-chord") Guard.Require(definition.Tip is "open" or "rounded", "DSL-TARGET");
        var leading = definition.Curves["leading"];
        var trailing = definition.Curves["trailing"];
        double root = Chord(leading, trailing, 0);
        double corner = Chord(leading, trailing, 1);
        bool rounded = !definition.Corners.IsSharp;
        double tip = rounded ? WingEstimates.Chord(definition, 1) : corner;
        double typed = LengthExpression.ParseMeters(command.Text, new Dictionary<string, double>
        {
            ["span"] = definition.HalfSpan * 2,
            ["root_chord"] = root,
            ["tip_chord"] = tip
        });
        Guard.Require(typed > 0 && double.IsFinite(typed), "DSL-UNIT");
        if (command.Name == "tip-chord" && rounded)
        {
            if (definition.Corners.Round) throw new ContractError("DSL-LOCK", TipCornerMath.RoundLockReason);
            var (report, patched) = Report(SolveFlat(parsed, corner, tip, typed), "tip-chord");
            return (report with { TypedMeters = typed }, patched);
        }
        return Scale(parsed, command.Name == "root-chord" ? "root-chord" : "tip-chord", typed, command.Name);
    }

    /// <summary>
    /// Ruling 282: a Notebook candidate's tip chord is its flat tip edge. Returns the parse of <paramref name="seed"/> with
    /// the corner chord solved so the flat edge is <paramref name="flatMeters"/>; <paramref name="seed"/> itself when the
    /// corners are sharp. The result is not assessed: the Notebook's area solve builds several planforms and certifies
    /// only the one it keeps (<see cref="RequireCertified"/>).
    /// </summary>
    internal static SourceParse WithFlatTipChord(SourceParse seed, double flatMeters)
    {
        var definition = seed.Definition!;
        if (definition.Corners.IsSharp) return seed;
        if (definition.Corners.Round) throw new ContractError("DSL-LOCK", TipCornerMath.RoundLockReason);
        double corner = Chord(definition.Curves["leading"], definition.Curves["trailing"], 1);
        return SolveFlat(seed, corner, WingEstimates.Chord(definition, 1), flatMeters).Again;
    }

    /// <summary>
    /// The flat edge is the corner chord less both blends, and the blends barely change as the corner chord moves, so
    /// d(flat)/d(corner) ≈ 1: each step adds the flat's shortfall to the corner chord. A fixed step count keeps it
    /// deterministic; a flat that has not met the typed length within it is refused, never accepted approximately.
    /// Every step patches the same seed, so its rails are sampled once; steps only fit, patch and re-parse, and the fit
    /// report and the assessment are made once, on the settled patch.
    /// </summary>
    private static Scaled SolveFlat(SourceParse seed, double corner, double flat, double typed)
    {
        var rails = Sample(seed.Definition!);
        double next = corner + (typed - flat);
        for (int step = 0; step < FlatSteps; step++)
        {
            Guard.Require(next > 0 && double.IsFinite(next), "DSL-EDGES-CROSS");
            var scaled = Patch(seed, rails, "tip-chord", next);
            double reached = WingEstimates.Chord(scaled.Again.Definition!, 1);
            if (Math.Abs(reached - typed) <= FlatToleranceMeters) return scaled;
            next += typed - reached;
        }
        throw new ContractError("DSL-NOT-ASSESSED", TipCornerMath.FlatUnsettledReason);
    }

    /// <summary>A chord edit's patched rails, before its fit report and assessment.</summary>
    private sealed record Scaled(byte[] Patched, SourceParse Again, Curve Leading, Curve Trailing, double Typed, double Factor,
        bool RootEdit, bool RootFlat, double Delta, string Rule);

    private static (DimensionReport Report, byte[] Patched) Scale(SourceParse seed, string edit, double typed, string reported) =>
        Report(Patch(seed, Sample(seed.Definition!), edit, typed), reported);

    /// <summary>Both rails' ordinates at one spanwise station.</summary>
    private readonly record struct Station(double Eta, double Le, double Te);

    /// <summary>One rail's fit rows on a seed: each sample's spline basis row and its station.</summary>
    private sealed record FitRows(double[][] Basis, Station[] Stations);

    /// <summary>
    /// A seed's rails, their root-mirror locks, end stations and fit rows. All of it depends only on the seed, never on the
    /// typed chord, so a solve that patches one seed several times samples it once.
    /// </summary>
    private sealed record Rails(Curve Leading, Curve Trailing, bool LeadingMirror, bool TrailingMirror, Station Root, Station Tip,
        FitRows LeadRows, FitRows TrailRows);

    private static Rails Sample(Definition definition)
    {
        RebuildWork.Current.RailSamplings++;
        var leading = definition.Curves["leading"];
        var trailing = definition.Curves["trailing"];
        return new Rails(leading, trailing, Mirrored(definition, "leading"), Mirrored(definition, "trailing"),
            At(leading, trailing, 0), At(leading, trailing, 1),
            Rows(leading, eta => At(leading, trailing, eta)), Rows(trailing, eta => At(leading, trailing, eta)));
    }

    private static FitRows Rows(Curve curve, Func<double, Station> station)
    {
        var eta = Samples(curve);
        var basis = new double[eta.Count][];
        var stations = new Station[eta.Count];
        for (int row = 0; row < eta.Count; row++)
        {
            basis[row] = SplineBasis.Values(curve.Knots, curve.Degree, ParameterAt(curve, eta[row]));
            stations[row] = station(eta[row]);
        }
        return new FitRows(basis, stations);
    }

    private static Station At(Curve leading, Curve trailing, double eta) => new(eta, Ordinate(leading, eta), Ordinate(trailing, eta));

    private static Scaled Patch(SourceParse seed, Rails rails, string edit, double typed)
    {
        RebuildWork.Current.Patches++;
        var leading = rails.Leading;
        var trailing = rails.Trailing;
        double root = Chord(leading, trailing, 0);
        double tip = Chord(leading, trailing, 1);
        bool rootEdit = edit == "root-chord";
        double end = rootEdit ? root : tip;
        Guard.Require(end > 0 && double.IsFinite(end), "DSL-EDGES-CROSS");
        double factor = typed / end;
        bool leadingMirror = rails.LeadingMirror;
        bool trailingMirror = rails.TrailingMirror;
        bool rootFlat = leadingMirror || trailingMirror;
        string rule = rootFlat ? RootFlat : Linear;
        if (!TargetsStayPositive(rails, factor, rootEdit, rootFlat))
            throw new ContractError("DSL-EDGES-CROSS");
        bool leadingVerticalTip = TipCapMath.IsVerticalTip(leading);
        bool trailingVerticalTip = TipCapMath.IsVerticalTip(trailing);
        double leadTipDx = leading.Points[^1][1] - leading.Points[^2][1];
        double trailTipDx = trailing.Points[^1][1] - trailing.Points[^2][1];
        var leadExtra = leadingVerticalTip ? VerticalTipConstraint(leading.Points.Length, leadTipDx) : null;
        var trailExtra = trailingVerticalTip ? VerticalTipConstraint(trailing.Points.Length, trailTipDx) : null;
        Func<Station, double> leadTarget = station => LeadingTarget(station, factor, rootEdit, rootFlat);
        Func<Station, double> trailTarget = station => TrailingTarget(station, factor, rootEdit, rootFlat);
        double[] lead = FitOrdinates(leading, rails.LeadRows, leadTarget(rails.Root), leadTarget(rails.Tip), leadTarget, leadingMirror, leadExtra);
        double[] trail = FitOrdinates(trailing, rails.TrailRows, trailTarget(rails.Root), trailTarget(rails.Tip), trailTarget, trailingMirror, trailExtra);
        double delta = rootEdit ? lead[0] : 0;
        Shift(lead, delta);
        Shift(trail, delta);
        if (rootEdit)
        {
            lead[0] = +0d;
            if (leadingMirror) lead[1] = lead[0];
            trail[0] = typed;
            if (trailingMirror) trail[1] = trail[0];
        }
        else
        {
            trail[^1] = lead[^1] + typed;
            if (leadingVerticalTip) lead[^2] = lead[^1] - leadTipDx;
            if (trailingVerticalTip) trail[^2] = trail[^1] - trailTipDx;
        }
        byte[] patched = WriteOrdinates(seed, ("leading", lead), ("trailing", trail));
        RebuildWork.Current.Parses++;
        var again = FoilSource.Parse(patched);
        Guard.Require(again.IsParsed && again.Definition is not null, "DSL-PATCH");
        var fittedLead = again.Definition!.Curves["leading"];
        var fittedTrail = again.Definition.Curves["trailing"];
        Same(fittedLead, lead);
        Same(fittedTrail, trail);
        return new Scaled(patched, again, leading, trailing, typed, factor, rootEdit, rootFlat, delta, rule);
    }

    private static (DimensionReport Report, byte[] Patched) Report(Scaled s, string reported)
    {
        var fittedLead = s.Again.Definition!.Curves["leading"];
        var fittedTrail = s.Again.Definition.Curves["trailing"];
        double residual = Departure(s.Leading, s.Trailing, fittedLead, fittedTrail, s.Factor, s.RootEdit, s.RootFlat, s.Delta, linear: false);
        double deviation = Departure(s.Leading, s.Trailing, fittedLead, fittedTrail, s.Factor, s.RootEdit, false, s.Delta, linear: true);
        RequireCertified(s.Again);
        return (new DimensionReport(reported, s.Typed, s.Rule, residual, FitToleranceMeters, deviation, s.RootEdit ? -s.Delta : 0,
            residual > FitToleranceMeters), s.Patched);
    }

    /// <summary>Refuses a patched planform that does not certify: crossing edges as <c>DSL-EDGES-CROSS</c>, else <c>DSL-NOT-ASSESSED</c>.</summary>
    internal static void RequireCertified(SourceParse again)
    {
        RebuildWork.Current.Assessments++;
        var assessment = Geometry.Assess(again);
        if (assessment.Status == GeometryStatus.Certified) return;
        if (assessment.Reason is "Continuous chord is nonpositive." or "Rail hulls do not certify strictly positive chord.")
            throw new ContractError("DSL-EDGES-CROSS");
        throw new ContractError("DSL-NOT-ASSESSED");
    }

    internal static double[] FitOrdinates(Curve curve, Func<double, double> target, bool mirror,
        IReadOnlyList<(double[] Coefficients, double Bound)>? extra = null) =>
        FitOrdinates(curve, Rows(curve, eta => new Station(eta, 0, 0)), target(0), target(1), station => target(station.Eta), mirror, extra);

    /// <summary>
    /// Fits <paramref name="curve"/>'s ordinates to <paramref name="target"/> at its sampled stations, with the end
    /// ordinates held at <paramref name="start"/> and <paramref name="end"/> (the target at the root and tip).
    /// </summary>
    private static double[] FitOrdinates(Curve curve, FitRows fitRows, double start, double end, Func<Station, double> target,
        bool mirror, IReadOnlyList<(double[] Coefficients, double Bound)>? extra)
    {
        int count = curve.Points.Length;
        Guard.Require(count >= 2, "DSL-CURVE");
        int rows = fitRows.Stations.Length;
        var design = new double[rows, count];
        var values = new double[rows];
        var weight = new double[rows];
        for (int row = 0; row < rows; row++)
        {
            double[] basis = fitRows.Basis[row];
            for (int column = 0; column < count; column++) design[row, column] = basis[column];
            values[row] = target(fitRows.Stations[row]);
            weight[row] = 1;
        }
        int hard = 2 + (mirror ? 1 : 0) + (extra?.Count ?? 0);
        var coefficients = new double[hard, count];
        var bounds = new double[hard];
        coefficients[0, 0] = 1;
        bounds[0] = start;
        coefficients[1, count - 1] = 1;
        bounds[1] = end;
        int next = 2;
        if (mirror)
        {
            coefficients[next, 0] = 1;
            coefficients[next, 1] = -1;
            next++;
        }
        if (extra is not null)
        {
            foreach (var (row, bound) in extra)
            {
                Guard.Require(row.Length == count, "DSL-CURVE");
                for (int column = 0; column < count; column++) coefficients[next, column] = row[column];
                bounds[next] = bound;
                next++;
            }
        }
        double[] solved = ConstrainedFit.Solve(design, values, weight, new double[count, count], 0, coefficients, bounds);
        solved[0] = start == 0 ? 0 : start;
        solved[count - 1] = end == 0 ? 0 : end;
        if (mirror) solved[1] = solved[0];
        for (int index = 0; index < count; index++) if (solved[index] == 0) solved[index] = 0;
        return solved;
    }

    private static bool TargetsStayPositive(Rails rails, double factor, bool rootEdit, bool rootFlat)
    {
        foreach (var station in rails.LeadRows.Stations.Concat(rails.TrailRows.Stations))
        {
            double chord = station.Te - station.Le;
            double scale = Blend(station.Eta, factor, rootEdit, rootFlat);
            if (!double.IsFinite(chord) || !double.IsFinite(scale) || chord <= 0 || scale <= 0 || chord * scale <= 0)
                return false;
        }
        return true;
    }

    private static double Departure(Curve originalLead, Curve originalTrail, Curve fittedLead, Curve fittedTrail,
        double factor, bool rootEdit, bool rootFlat, double delta, bool linear)
    {
        bool flat = !linear && rootFlat;
        double max = 0;
        void Scan(Curve fitted, bool lead)
        {
            foreach (double eta in Samples(fitted))
            {
                double actual = Ordinate(fitted, eta);
                var station = At(originalLead, originalTrail, eta);
                double goal = (lead
                    ? LeadingTarget(station, factor, rootEdit, flat)
                    : TrailingTarget(station, factor, rootEdit, flat)) - delta;
                max = Math.Max(max, Math.Abs(actual - goal));
            }
        }
        Scan(fittedLead, true);
        Scan(fittedTrail, false);
        return max;
    }

    private static double LeadingTarget(Station station, double factor, bool rootEdit, bool rootFlat)
    {
        double chord = station.Te - station.Le;
        double scale = Blend(station.Eta, factor, rootEdit, rootFlat);
        return station.Le + (1 - scale) * chord / 4;
    }

    private static double TrailingTarget(Station station, double factor, bool rootEdit, bool rootFlat)
    {
        double chord = station.Te - station.Le;
        double scale = Blend(station.Eta, factor, rootEdit, rootFlat);
        return station.Le + chord / 4 + 3 * scale * chord / 4;
    }

    private static double Blend(double eta, double factor, bool rootEdit, bool rootFlat)
    {
        if (rootFlat)
            return rootEdit ? factor + (1 - factor) * eta * eta : 1 + (factor - 1) * eta * eta;
        return rootEdit ? factor + (1 - factor) * eta : 1 + (factor - 1) * eta;
    }

    private static IReadOnlyList<(double[] Coefficients, double Bound)> VerticalTipConstraint(int count, double tipDx)
    {
        var row = new double[count];
        row[count - 1] = 1.0;
        row[count - 2] = -1.0;
        return [(row, tipDx)];
    }

    private static bool Mirrored(Definition definition, string channel) =>
        definition.Locks.Any(item => item.Kind == "root_mirror" && item.Channel.Text == channel);

    private static void Shift(double[] values, double delta)
    {
        if (delta == 0) return;
        for (int index = 0; index < values.Length; index++)
        {
            values[index] -= delta;
            if (values[index] == 0) values[index] = 0;
        }
    }

    /// <summary>
    /// Writes each rail's changed ordinates into <paramref name="parsed"/>'s text in one pass: every edit is located in the
    /// same parse and applied from the end of the text back, so no edit moves another's span.
    /// </summary>
    private static byte[] WriteOrdinates(SourceParse parsed, params (string Rail, double[] Ordinates)[] rails)
    {
        Guard.Require(parsed.IsParsed && parsed.Definition is not null, "DSL-PATCH");
        var definition = parsed.Definition!;
        string text = FoilSource.Utf8.GetString(parsed.Source);
        var edits = new List<(int Start, int End, string Value)>();
        foreach (var (rail, ordinates) in rails)
        {
            var curve = definition.Curves[rail];
            Guard.Require(ordinates.Length == curve.Points.Length, "DSL-PATCH");
            for (int index = 0; index < ordinates.Length; index++)
            {
                double ordinate = ordinates[index] == 0 ? 0 : ordinates[index];
                if (Bits(curve.Points[index][1]) == Bits(ordinate)) continue;
                edits.Add((curve.Ordinates[index].Start, curve.Ordinates[index].End, FoilSource.ExactDecimal(ordinate, definition.UnitScale)));
            }
        }
        foreach (var edit in edits.OrderByDescending(item => item.Start))
            text = string.Concat(text.AsSpan(0, edit.Start), edit.Value, text.AsSpan(edit.End));
        return FoilSource.Utf8.GetBytes(text);
    }

    private static void Same(Curve curve, double[] ordinates)
    {
        Guard.Require(curve.Points.Length == ordinates.Length, "DSL-PATCH");
        for (int index = 0; index < ordinates.Length; index++)
        {
            double ordinate = ordinates[index] == 0 ? 0 : ordinates[index];
            Guard.Require(Bits(curve.Points[index][1]) == Bits(ordinate), "DSL-PATCH");
        }
    }

    private static long Bits(double value) => BitConverter.DoubleToInt64Bits(value);

    private static List<double> Samples(Curve curve)
    {
        var samples = new List<double>(220);
        void Add(double eta)
        {
            if (!double.IsFinite(eta)) return;
            eta = Math.Clamp(eta, 0, 1);
            for (int index = 0; index < samples.Count; index++) if (samples[index] == eta) return;
            samples.Add(eta);
        }
        for (int index = 0; index <= 200; index++) Add(index / 200d);
        foreach (double knot in curve.Knots) Add(Abscissa(curve, Math.Clamp(knot, 0, 1)));
        return samples;
    }

    private static double Chord(Curve leading, Curve trailing, double eta) => Ordinate(trailing, eta) - Ordinate(leading, eta);
    private static double Ordinate(Curve curve, double eta) => Dot(curve, ParameterAt(curve, eta), 1);
    private static double Abscissa(Curve curve, double parameter) => Dot(curve, parameter, 0);

    private static double ParameterAt(Curve curve, double eta)
    {
        if (eta <= 0) return 0;
        if (eta >= 1) return 1;
        double low = 0, high = 1;
        for (int step = 0; step < 60; step++)
        {
            double mid = (low + high) / 2;
            if (Abscissa(curve, mid) < eta) low = mid;
            else high = mid;
        }
        return (low + high) / 2;
    }

    private static double Dot(Curve curve, double parameter, int coordinate)
    {
        double[] basis = SplineBasis.Values(curve.Knots, curve.Degree, parameter);
        double value = 0;
        for (int index = 0; index < basis.Length; index++) value += basis[index] * curve.Points[index][coordinate];
        return value;
    }
}
