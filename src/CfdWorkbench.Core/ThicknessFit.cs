namespace CfdWorkbench.Core;

/// <summary>
/// Refits thickness-channel ordinates so scoped stations match the edited profile's max(upper − lower), or so one station takes a
/// given t/c while every other station of the foil keeps its own.
/// Knots and CV abscissae stay fixed. Inactive CVs are pinned so the change stays in the active B-spline support.
/// </summary>
internal static class ThicknessFit
{
    private const double Lambda = 1e-6;
    private const int Samples = 101;
    private const double ResidualLimit = 1e-9;
    private const double ChangeFloor = 1e-12;
    private const double BasisDust = 1e-15;
    private const int Grid = 1001;

    internal readonly record struct View(ThicknessProposal Proposal, string? Fault);

    internal static byte[] Fit(byte[] source, string profileName)
    {
        if (!TryLoad(source, profileName, out var loaded, out string? fault) || fault is not null) return source;
        if (Solve(loaded) is not { } solved) return source;
        try { return FoilSource.PatchChannelOrdinates(source, solved); }
        catch (ContractError error) when (error.Code == "DSL-PATCH") { return source; }
    }

    /// <summary>
    /// The source with the step's t/c at the station and every other station's t/c held, or moved by the same difference, or a refusal
    /// (<see cref="StationThickness"/>); never the source unchanged in place of a refusal.
    /// </summary>
    internal static (byte[] Bytes, StationThicknessChange Change) FitStation(byte[] source, int assignment, SectionStep.StationThickness step)
    {
        var parsed = FoilSource.Parse(source);
        var definition = parsed.Definition ?? throw new ContractError("DSL-PROFILE-TARGET");
        Guard.Require((uint)assignment < (uint)definition.Assignments.Length && definition.Curves.ContainsKey("thickness"), "DSL-PROFILE-TARGET");
        double[] etas = definition.Assignments.Select(item => item.Eta).ToArray();
        var loaded = Load(parsed, etas, new double[etas.Length]);
        double[] present = etas.Select(eta => Evaluate(loaded, loaded.Ordinates, eta)).ToArray();
        double wanted = step.Change ? present[assignment] + step.Ratio : step.Ratio;
        double difference = wanted - present[assignment];
        string? changes = null;
        ContractError Refuse(string code, params string[] stations)
        {
            string value = (wanted * 100).ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) + " %";
            var error = new ContractError(code, StationThickness.Refusal(code, StationNames.Of(assignment, etas[assignment]), value, stations, changes));
            error.Data[StationThickness.TargetKey] = wanted;
            error.Data[StationThickness.StationsKey] = stations;
            error.Data[StationThickness.ChangesKey] = changes;
            return error;
        }
        if (!(wanted > 0 && wanted < 1)) throw Refuse(StationThickness.Range);
        string[] outside = !step.AllStations ? [] : Enumerable.Range(0, etas.Length).Where(index => present[index] + difference is not (> 0 and < 1))
            .Select(index => StationNames.Of(index, etas[index])).ToArray();
        if (outside.Length > 0) throw Refuse(StationThickness.Outside, outside);
        double[] targets = step.AllStations ? present.Select(ratio => ratio + difference).ToArray() : (double[])present.Clone();
        targets[assignment] = wanted;
        loaded = Load(parsed, etas, targets);
        if (LockFault(loaded) is not null) throw Refuse(StationThickness.Locked);
        // Every point moved by one amount moves the whole curve by it: the basis sums to 1, so there is nothing to fit.
        if ((step.AllStations ? loaded.Ordinates.Select(ordinate => ordinate + difference).ToArray() : Solve(loaded)) is not { } solved)
        {
            // Without a lock the cause is that other stations, held where they are, fix the edited one too. The farthest stations are held
            // first, so the ones that fail to join are the ones nearest to the edited one.
            // assume: a lock elsewhere on the curve could be the cause too, but no foil with a lock is ever certified (Geometry.Assess).
            if (loaded.Constraints.Any(item => item.Kind != "root_mirror")) throw Refuse(StationThickness.Locked);
            var held = new List<int> { assignment };
            var failed = new List<int>();
            foreach (int other in Enumerable.Range(0, etas.Length).Where(index => index != assignment)
                .OrderByDescending(index => Math.Abs(etas[index] - etas[assignment])))
            {
                int[] trial = [.. held, other];
                bool holds = Solve(Load(parsed, trial.Select(index => etas[index]).ToArray(), trial.Select(index => targets[index]).ToArray())) is not null;
                (holds ? held : failed).Add(other);
            }
            throw Refuse(StationThickness.Held, failed.Order().Select(index => StationNames.Of(index, etas[index])).ToArray());
        }
        if (Violates(loaded, solved)) throw Refuse(StationThickness.Locked);
        // The held stations alone say nothing of the wing between them: close or many stations make the curve swing there, against the step too.
        double lowest = double.PositiveInfinity, highest = double.NegativeInfinity;
        bool inside = true;
        for (int index = 0; index < Grid; index++)
        {
            double eta = index / (double)(Grid - 1), now = Evaluate(loaded, solved, eta), moved = now - Evaluate(loaded, loaded.Ordinates, eta);
            (lowest, highest) = (Math.Min(lowest, moved), Math.Max(highest, moved));
            inside &= now is > 0 and < 1;
        }
        var (against, with) = difference >= 0 ? (-lowest, highest) : (highest, -lowest);
        changes = StationThickness.Changes(lowest, highest);
        if (against > StationThickness.LargestAgainst * Math.Abs(difference) + ResidualLimit || with > StationThickness.LargestWith * Math.Abs(difference) + ResidualLimit)
            throw Refuse(StationThickness.Swing);
        if (!inside) throw Refuse(StationThickness.Between);
        byte[] bytes = FoilSource.PatchChannelOrdinates(source, solved);
        var (start, end) = Affected(loaded, loaded.Ordinates, solved);
        return (bytes, new(etas[assignment], present[assignment], wanted, start, end, WingEstimates.From(bytes, "Preview", 0).MaxThicknessRatio, false) 
            { LowestChange = lowest, HighestChange = highest, Stations = step.AllStations ? etas.Length : 1 });
    }

    // The ordinates that give each station its target, or null when there are none.
    private static double[]? Solve(Loaded loaded)
    {
        int count = loaded.Ordinates.Length;
        double[] etas = loaded.Etas;
        double[] targets = loaded.Targets;
        var rows = new List<double[]>();
        var bound = new List<double>();
        var free = new bool[count];
        for (int index = 0; index < etas.Length; index++)
        {
            double[] row = Row(loaded, etas[index]);
            rows.Add(row);
            bound.Add(targets[index]);
            Mark(free, row);
        }
        if (loaded.Mirror && (free[0] || free[1])) { free[0] = true; free[1] = true; }
        foreach (var constraint in loaded.Constraints)
        {
            if (constraint.Kind == "value" && constraint.Eta is double eta)
            {
                if (etas.Any(item => Math.Abs(item - eta) <= ResidualLimit)) continue;
                double[] row = Row(loaded, eta);
                rows.Add(row);
                bound.Add(constraint.Values[0]);
                Mark(free, row);
            }
            else if (constraint.Kind == "freeze" && constraint.VertexId is string id)
            {
                int index = Array.IndexOf(loaded.Ids, id);
                if ((uint)index >= (uint)count) return null;
                var row = Unit(count, index);
                rows.Add(row);
                bound.Add(constraint.Values[1]);
                free[index] = true;
            }
        }
        if (loaded.Mirror && free[0] && free[1])
        {
            var row = new double[count];
            row[0] = 1;
            row[1] = -1;
            rows.Add(row);
            bound.Add(0);
        }
        var pinned = new bool[count];
        for (int index = 0; index < count; index++)
        {
            if (free[index]) continue;
            rows.Add(Unit(count, index));
            bound.Add(loaded.Ordinates[index]);
            pinned[index] = true;
        }
        var basis = new double[Samples, count];
        var samples = new double[Samples];
        var weights = new double[Samples];
        for (int sample = 0; sample < Samples; sample++)
        {
            double[] row = Row(loaded, sample / (double)(Samples - 1));
            double value = 0;
            for (int column = 0; column < count; column++)
            {
                basis[sample, column] = row[column];
                value += row[column] * loaded.Ordinates[column];
            }
            samples[sample] = value;
            weights[sample] = 1;
        }
        // F is zero: a ridge toward the origin would move the whole channel by more than the affected-span floor.
        var smoothing = new double[count, count];
        if (Independent(rows, bound) is not var (kept, values)) return null;
        double[] solved;
        try { solved = ConstrainedFit.Solve(basis, samples, weights, smoothing, Lambda, Matrix(kept), values); }
        catch (ContractError error) when (error.Code == "GEOMETRY-FIT-SINGULAR") { return null; }
        catch (ArgumentException) { return null; }
        if (solved.Any(value => !double.IsFinite(value))) return null;
        for (int index = 0; index < etas.Length; index++) Project(solved, rows[index], targets[index]);
        Snap(solved, rows, bound);
        if (!EnforceMirror(solved, loaded.Mirror, pinned)) return null;
        for (int index = 0; index < etas.Length; index++) Project(solved, rows[index], targets[index]);
        if (!EnforceMirror(solved, loaded.Mirror, pinned)) return null;
        return Residuals(loaded, solved).Any(item => Math.Abs(item) > ResidualLimit) ? null : solved;
    }

    // The rows that say something new, or null when two contradict each other. Stations that share a span of the curve can depend on each
    // other: a row that follows from the rows before it is satisfied with them, and it would make the system singular (geometry lens, 2026-12-30).
    private static (List<double[]> Rows, double[] Bound)? Independent(List<double[]> rows, List<double> bound)
    {
        var kept = new List<double[]>();
        var values = new List<double>();
        var directions = new List<(double[] Unit, double Value)>();
        for (int index = 0; index < rows.Count; index++)
        {
            double[] rest = Copy(rows[index]);
            double value = bound[index];
            // Twice: one pass of Gram-Schmidt leaves rounding of the size of what it took away.
            for (int pass = 0; pass < 2; pass++)
                foreach (var (unit, at) in directions)
                {
                    double along = Dot(rest, unit);
                    for (int column = 0; column < rest.Length; column++) rest[column] -= along * unit[column];
                    value -= along * at;
                }
            double length = Math.Sqrt(Dot(rest, rest));
            if (length <= ResidualLimit)
            {
                if (Math.Abs(value) > ResidualLimit) return null;
                continue;
            }
            directions.Add((rest.Select(item => item / length).ToArray(), value / length));
            kept.Add(rows[index]);
            values.Add(bound[index]);
        }
        return (kept, values.ToArray());
    }

    private static double Dot(double[] left, double[] right)
    {
        double sum = 0;
        for (int index = 0; index < left.Length; index++) sum += left[index] * right[index];
        return sum;
    }

    // A stored lock or limit that the solved curve would break.
    private static bool Violates(Loaded loaded, double[] solved) => loaded.Constraints.Any(item => item.Kind switch
    {
        "value" when item.Eta is double eta => Math.Abs(Evaluate(loaded, solved, eta) - item.Values[0]) > ResidualLimit,
        "freeze" or "bounds" when Array.IndexOf(loaded.Ids, item.VertexId) is var index => index < 0 ||
            solved[index] < item.Values[item.Kind == "freeze" ? 1 : 0] - ResidualLimit || solved[index] > item.Values[1] + ResidualLimit,
        _ => false
    });

    internal static View Describe(byte[] source, string profileName, byte[] baseline)
    {
        if (!TryLoad(source, profileName, out var loaded, out string? fault))
            return new(Empty(), fault ?? "DSL-PROFILE-TARGET");
        double[] current = loaded.Ordinates;
        double[] residuals = Residuals(loaded, current);
        fault ??= LockFault(loaded);
        if (fault is null && residuals.Any(item => Math.Abs(item) > ResidualLimit)) fault = "GEOMETRY-FIT-SINGULAR";
        double[] origin = Ordinates(baseline);
        var (start, end) = Affected(loaded, origin, current);
        var proposal = new ThicknessProposal(Copy(loaded.Etas), Copy(loaded.Targets), residuals, start, end);
        return new(proposal, fault);
    }

    private sealed class Loaded
    {
        internal required double[] Etas { get; init; }
        internal required double[] Targets { get; init; }
        internal required double[] Knots { get; init; }
        internal required int Degree { get; init; }
        internal required double[] Abscissae { get; init; }
        internal required double[] Ordinates { get; init; }
        internal required string[] Ids { get; init; }
        internal required bool Mirror { get; init; }
        internal required IReadOnlyList<AuthoredConstraint> Constraints { get; init; }
    }

    private static bool TryLoad(byte[] source, string profileName, out Loaded loaded, out string? fault)
    {
        loaded = null!;
        fault = null;
        var parsed = FoilSource.Parse(source);
        var definition = parsed.Definition;
        if (definition is null || !definition.Curves.ContainsKey("thickness"))
        {
            fault = "DSL-PROFILE-TARGET";
            return false;
        }
        var profile = definition.Profiles.FirstOrDefault(item => item.Name == profileName);
        if (profile is null) { fault = "DSL-PROFILE-TARGET"; return false; }
        double[] etas = definition.Assignments.Where(item => definition.Profiles[item.Profile].Name == profileName).Select(item => item.Eta).ToArray();
        if (etas.Length == 0) { fault = "DSL-PROFILE-TARGET"; return false; }
        double target;
        try { target = Maximum(profile); }
        catch (ProofRefusal) { fault = "DSL-GEOMETRY"; return false; }
        if (!double.IsFinite(target) || target <= 0) { fault = "DSL-GEOMETRY"; return false; }
        loaded = Load(parsed, etas, Enumerable.Repeat(target, etas.Length).ToArray());
        fault = LockFault(loaded);
        return true;
    }

    private static Loaded Load(SourceParse parsed, double[] etas, double[] targets)
    {
        var channel = parsed.Definition!.Curves["thickness"];
        var constraints = parsed.Authored().Constraints.Where(item => item.Channel == "thickness").ToArray();
        return new Loaded
        {
            Etas = etas,
            Targets = targets,
            Knots = channel.Knots,
            Degree = channel.Degree,
            Abscissae = channel.Points.Select(point => point[0]).ToArray(),
            Ordinates = channel.Points.Select(point => point[1]).ToArray(),
            Ids = channel.Ids,
            Mirror = constraints.Any(item => item.Kind == "root_mirror"),
            Constraints = constraints
        };
    }

    // assume: the two sides share knots and x(t), so the maximum over the spline parameter is the maximum over chord x.
    // A mismatched abscissa mapping is already refused by geometry certification.
    private static double Maximum(ProfileDefinition profile)
    {
        var watch = new ProofBudget();
        var upper = Bernstein.Spans(profile.Upper, watch);
        var lower = Bernstein.Spans(profile.Lower, watch);
        if (upper.Length != lower.Length) throw new ProofRefusal("Profile sides do not share a thickness parameter.");
        var difference = new Rational[upper.Length][];
        for (int span = 0; span < upper.Length; span++)
        {
            if (upper[span].Y.Length != lower[span].Y.Length) throw new ProofRefusal("Profile sides do not share a thickness degree.");
            difference[span] = new Rational[upper[span].Y.Length];
            for (int index = 0; index < difference[span].Length; index++)
                difference[span][index] = upper[span].Y[index] - lower[span].Y[index];
        }
        var maximum = Bernstein.Maximum(difference, watch);
        return (maximum.Lower.Down() + maximum.Upper.Up()) / 2;
    }

    private static string? LockFault(Loaded loaded)
    {
        foreach (var constraint in loaded.Constraints)
        {
            if (constraint.Kind == "value" && constraint.Eta is double eta)
            {
                int station = Array.FindIndex(loaded.Etas, item => Math.Abs(item - eta) <= ResidualLimit);
                if (station >= 0 && Math.Abs(constraint.Values[0] - loaded.Targets[station]) > ResidualLimit) return "DSL-LOCK";
            }
            else if (constraint.Kind == "freeze" && constraint.VertexId is string id)
            {
                int index = Array.IndexOf(loaded.Ids, id);
                if ((uint)index >= (uint)loaded.Ordinates.Length) return "DSL-LOCK";
                for (int station = 0; station < loaded.Etas.Length; station++)
                {
                    double[] row = Row(loaded, loaded.Etas[station]);
                    if (row[index] == 1 && row.Count(value => value != 0) == 1 && Math.Abs(constraint.Values[1] - loaded.Targets[station]) > ResidualLimit)
                        return "DSL-LOCK";
                }
            }
            else if (constraint.Kind == "bounds" && constraint.VertexId is string bounded)
            {
                int index = Array.IndexOf(loaded.Ids, bounded);
                if ((uint)index >= (uint)loaded.Ordinates.Length) return "DSL-LOCK";
                double low = constraint.Values[0], high = constraint.Values[1];
                for (int station = 0; station < loaded.Etas.Length; station++)
                {
                    double[] row = Row(loaded, loaded.Etas[station]);
                    double target = loaded.Targets[station];
                    if (row[index] == 1 && row.Count(value => value != 0) == 1 && (target < low - ResidualLimit || target > high + ResidualLimit))
                        return "DSL-LOCK";
                }
            }
        }
        return null;
    }

    private static double[] Residuals(Loaded loaded, double[] ordinates)
    {
        var residuals = new double[loaded.Etas.Length];
        for (int index = 0; index < residuals.Length; index++)
            residuals[index] = Evaluate(loaded, ordinates, loaded.Etas[index]) - loaded.Targets[index];
        return residuals;
    }

    private static (double Start, double End) Affected(Loaded loaded, double[] origin, double[] updated)
    {
        double start = double.NaN, end = double.NaN;
        for (int index = 0; index < Grid; index++)
        {
            double eta = index / (double)(Grid - 1);
            double delta = Math.Abs(Evaluate(loaded, updated, eta) - Evaluate(loaded, origin, eta));
            if (delta <= ChangeFloor) continue;
            if (double.IsNaN(start)) start = eta;
            end = eta;
        }
        if (double.IsNaN(start)) return (loaded.Etas.Min(), loaded.Etas.Max());
        return (start, end);
    }

    private static double[] Ordinates(byte[] source)
    {
        var channel = FoilSource.Parse(source).Definition!.Curves["thickness"];
        return channel.Points.Select(point => point[1]).ToArray();
    }

    private static double Evaluate(Loaded loaded, double[] ordinates, double eta)
    {
        double[] row = Row(loaded, eta);
        double sum = 0;
        for (int index = 0; index < ordinates.Length; index++) sum += row[index] * ordinates[index];
        return sum;
    }

    private static double[] Row(Loaded loaded, double eta)
    {
        double[] row = SplineBasis.Values(loaded.Knots, loaded.Degree, Parameter(loaded, eta));
        for (int index = 0; index < row.Length; index++)
            if (Math.Abs(row[index]) <= BasisDust) row[index] = 0;
        return row;
    }

    private static double Parameter(Loaded loaded, double eta)
    {
        if (eta <= 0) return 0;
        if (eta >= 1) return 1;
        double low = 0, high = 1;
        for (int step = 0; step < 60; step++)
        {
            double mid = (low + high) / 2;
            if (Abscissa(loaded, mid) < eta) low = mid;
            else high = mid;
        }
        return (low + high) / 2;
    }

    private static double Abscissa(Loaded loaded, double parameter)
    {
        double[] row = SplineBasis.Values(loaded.Knots, loaded.Degree, parameter);
        double sum = 0;
        for (int index = 0; index < loaded.Abscissae.Length; index++) sum += row[index] * loaded.Abscissae[index];
        return sum;
    }

    private static void Mark(bool[] free, double[] row)
    {
        for (int index = 0; index < free.Length; index++)
            if (row[index] != 0) free[index] = true;
    }

    private static double[] Unit(int count, int index)
    {
        var row = new double[count];
        row[index] = 1;
        return row;
    }

    private static void Project(double[] ordinates, double[] row, double target)
    {
        double dot = 0, norm = 0;
        for (int index = 0; index < ordinates.Length; index++)
        {
            dot += row[index] * ordinates[index];
            norm += row[index] * row[index];
        }
        if (norm == 0) return;
        double scale = (target - dot) / norm;
        for (int index = 0; index < ordinates.Length; index++)
            if (row[index] != 0) ordinates[index] += scale * row[index];
    }

    private static void Snap(double[] ordinates, List<double[]> rows, List<double> bound)
    {
        for (int row = 0; row < rows.Count; row++)
        {
            int hit = Hit(rows[row]);
            if (hit >= 0) ordinates[hit] = bound[row];
        }
    }

    private static int Hit(double[] row)
    {
        int hit = -1;
        for (int index = 0; index < row.Length; index++)
        {
            if (row[index] == 0) continue;
            if (row[index] != 1 || hit >= 0) return -1;
            hit = index;
        }
        return hit;
    }

    private static bool EnforceMirror(double[] ordinates, bool mirror, bool[] pinned)
    {
        if (!mirror || ordinates[0] == ordinates[1]) return true;
        if (pinned[0] && pinned[1]) return Math.Abs(ordinates[0] - ordinates[1]) <= ResidualLimit;
        if (pinned[1]) ordinates[0] = ordinates[1];
        else ordinates[1] = ordinates[0];
        return true;
    }

    private static double[,] Matrix(List<double[]> rows)
    {
        var matrix = new double[rows.Count, rows[0].Length];
        for (int row = 0; row < rows.Count; row++)
            for (int column = 0; column < rows[0].Length; column++)
                matrix[row, column] = rows[row][column];
        return matrix;
    }

    private static double[] Copy(double[] values)
    {
        var copy = new double[values.Length];
        Array.Copy(values, copy, values.Length);
        return copy;
    }

    private static ThicknessProposal Empty() =>
        new(Array.Empty<double>(), Array.Empty<double>(), Array.Empty<double>(), 0, 0);
}
