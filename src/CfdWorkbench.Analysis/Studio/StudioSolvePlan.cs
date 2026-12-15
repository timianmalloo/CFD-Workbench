using System.Globalization;
using CfdWorkbench.Analysis.CfdRun;
using CfdWorkbench.Core;
using CfdWorkbench.Core.CfdRun;
using CfdWorkbench.Core.Studio;

namespace CfdWorkbench.Analysis.Studio;

/// <summary>One point of a confirmed setup: the SimReq scenario's id, its operating point, and whether the angle was found from a load.</summary>
public sealed record StudioSolvePoint(string ScenarioId, OperatingPoint Op, bool AngleFromLoad)
{
    public double SpeedKnots => Op.Speed / DisciplinePresets.KnotsToMps;
}

/// <summary>
/// What a confirmed <see cref="SimReqDocument"/> runs: its points, each the 3D wing case of <see cref="CfdCaseModels.WingRun"/>, the one
/// the Run area and <c>cfd-run run</c> solve. The plan adds no case of its own (two builders drift apart: the first one had another
/// turbulence model, estimated bounds and 15 C viscosity at every temperature), so a setting the wing run does not have is refused here.
/// </summary>
public sealed record StudioSolvePlan(string AcceptedId, string SurfaceHash, WaterRecord Water, double HalfSpanMeters,
    IReadOnlyList<FlowProfileStation> Stations, IReadOnlyList<StudioSolvePoint> Points, bool Experiment = false)
{
    /// <summary>
    /// The speeds Studio runs, in knots (Ruling 333 D1): <see cref="MinTargetKnots"/> to <see cref="MaxPlainKnots"/> plainly; above that
    /// to <see cref="MaxKnots"/> only as a stated experiment; from <see cref="MinKnots"/> to <see cref="MinTargetKnots"/> with a note; any
    /// other speed is refused. The wing run was checked from 6 to 30 knots (FR-077) in salt water at <see cref="CheckedCelsius"/>.
    /// </summary>
    // assume: the 30 knot cap is provisional (D1). Confirmed when FR-082's warm-water run decides it; if it moves, only MaxKnots moves.
    public const double MinKnots = 6.0, MinTargetKnots = 8.0, MaxPlainKnots = 25.0, MaxKnots = 30.0, CheckedCelsius = 15.0;

    /// <summary>The flag that makes a speed above <see cref="MaxPlainKnots"/> a stated experiment. Only the flag sets it; words may only stage it.</summary>
    public const string ExperimentCommand = "/solve --experiment";

    /// <summary>The setup's defaults, and the only values the wing run has: they are part of the case, not settings of it.</summary>
    public const int SurfaceInterval = 500, EstimatedMinutesPerPoint = 90;

    /// <summary>A load that needs an angle outside this is refused: the lattice that finds the angle has no stall.</summary>
    public const double MinHoldAlphaDeg = -4.0, MaxHoldAlphaDeg = 10.0;

    public const string SettingCode = "STU-SOLVE-SETTING", AngleCode = "STU-SOLVE-ANGLE", ChangedCode = "STU-SOLVE-CHANGED", SpeedCode = "STU-SOLVE-SPEED";

    /// <summary>The plan of <paramref name="doc"/> on the accepted revision. Throws a <see cref="ContractError"/> whose reason says what to change.
    /// <paramref name="experiment"/> is the typed <see cref="ExperimentCommand"/> flag: the setup document does not carry it.</summary>
    public static StudioSolvePlan From(AuthoringSession session, SimReqDocument doc, bool experiment = false)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(doc);
        var snapshot = session.Snapshot();
        if (SimReqValidator.Validate(doc, snapshot.SurfaceHash).Findings.FirstOrDefault(f => f.Severity == "error") is { } finding)
            throw new ContractError(finding.Code, finding.Message);
        foreach (var scenario in doc.Scenarios)
            if (scenario.Speed.TryToMps(out double mps) && SpeedRefusal(mps / DisciplinePresets.KnotsToMps, experiment) is { } refusal)
                throw new ContractError(SpeedCode, refusal);
        if (doc.Execution.PressureArm != "cpu_gamg")
            throw new ContractError(SettingCode, "The graphics-card solver is not connected to Studio yet. Type /solve --arm cpu to set the run up for the processor."); // COPY-1071

        doc.Physics.WaterTemp.TryToCelsius(out double celsius);
        var water = WaterTable.At(celsius, doc.Physics.WaterKind == "ittc_seawater" ? OperatingPoints.SaltSalinityGPerKg : 0.0);
        // Two scenarios at one speed and angle are one case: the second would end hours later as a run that already exists.
        var points = doc.Scenarios.Select(p => Point(snapshot.Source, p, water)).DistinctBy(p => p.Op).ToArray();
        var (v, wing) = (doc.Verification, CfdCaseModels.Wing(session, CfdBackendKind.OpenFoamEsi, points[0].Op, water));
        if (doc.Physics.Regime != SimReqDocument.SteadyRansSpalartAllmaras || v.Mesher != "structured" || v.Density != "standard" ||
            v.YPlusP95Max != MeshGateEvaluator.WallResolvedYPlusP95Limit || v.ClHalfBand != wing.ClHalfBandCap || v.CdHalfBand != wing.CdHalfBandCap ||
            v.MaxIterations != wing.MaxIterations || doc.Execution.InSituInterval != SurfaceInterval)
            throw new ContractError(SettingCode, "This setup asks for solver or mesh settings the wing run does not have. Type /solve to make a new one."); // COPY-1072
        var stations = FoilSource.Parse(snapshot.Source).Authored().Assignments.Select(a => new FlowProfileStation(a.Eta, a.ProfileName)).ToArray();
        return new(snapshot.AcceptedId, snapshot.SurfaceHash, water, Placement.TipOf(snapshot.Source).HalfSpanMeters, stations, points, experiment);
    }

    /// <summary>The speed as Studio shows it, to one decimal: the speed rule reads this, so 5.96 knots (shown 6) runs and 25.06 (shown 25.1) does not.</summary>
    public static double ShownKnots(double knots) => double.Parse(ShownText(knots), CultureInfo.InvariantCulture);

    private static string ShownText(double knots) => knots.ToString("0.#", CultureInfo.InvariantCulture);

    /// <summary>Why Studio does not run <paramref name="knots"/>, by name, or null when it does (D1).</summary>
    public static string? SpeedRefusal(double knots, bool experiment)
    {
        double shown = ShownKnots(knots);
        if (shown is < MinKnots or > MaxKnots)
            return $"Studio does not run {ShownText(knots)} knots: the wing run is checked from 6 to 30 knots. Choose a speed in that range."; // COPY-1100
        return shown > MaxPlainKnots && !experiment
            ? $"Studio does not run {ShownText(knots)} knots as a result: above 25 knots a run is an experiment. Type {ExperimentCommand} to set it up as one." // COPY-1101
            : null;
    }

    /// <summary>What a setup at these speeds says before it is confirmed, and again when it starts: the experiment call-out above 25 knots
    /// and the note below 8 knots (D1).</summary>
    public static IReadOnlyList<string> SpeedNotes(IEnumerable<double> knots, bool experiment)
    {
        var shown = knots.Select(ShownKnots).ToArray();
        var notes = new List<string>(2);
        if (experiment && shown.Any(k => k > MaxPlainKnots))
            notes.Add("Experiment: above 25 knots the wall layer is thinner and the mesh changes near 25.5 knots. It was checked on two wings only, at 3° in water at 15 °C."); // COPY-1102
        if (shown.Any(k => k < MinTargetKnots))
            notes.Add("Accuracy below 8 knots is not a product target: read this run as a guide."); // COPY-1103
        return notes;
    }

    /// <summary>The wing run's case at one point: the case the command line solves at the same speed, angle, depth and water.</summary>
    public TypedCaseModel Model(AuthoringSession session, StudioSolvePoint point)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(point);
        // The points solve for hours, one after another: one that starts after an edit would be a run of another wing under this plan's name.
        if (session.Snapshot().AcceptedId != AcceptedId)
            throw new ContractError(ChangedCode, "The foil has changed since the setup was confirmed. Type /solve to set up a run of this version."); // COPY-1077
        return CfdCaseModels.WingRun(session, point.Op, Water);
    }

    /// <summary>What reads <paramref name="model"/>'s flow from its case directory, while it solves and after.</summary>
    public FlowExtractionRequest FlowRequest(TypedCaseModel model, string runId, string caseDirectory) => new(
        caseDirectory, runId, AcceptedId, SurfaceHash, model.ComputeMeshHash(), HalfSpanMeters, model.Op.Speed, model.Op.AlphaDeg,
        Water.Rho, Water.Pv, model.Op.HRef, MeshGateEvaluator.WallResolvedYPlusMaxLimit, Stations, model.BackendPin.Version, "Spalart-Allmaras");

    /// <summary>What the wing run has been checked on, beside the plan's points: always said, because the open foil is rarely the checked one.</summary>
    public string CheckedOn()
    {
        // The wall layer is sized for speed over viscosity, so warm or fresh water at 30 knots is further out than 30 knots in the checked
        // water. This note stays until FR-082's warm-water run decides it (D1).
        double fastest = MaxKnots * DisciplinePresets.KnotsToMps / WaterTable.At(CheckedCelsius, OperatingPoints.SaltSalinityGPerKg).Nu;
        bool outside = Points.Any(p => p.Op.Speed / Water.Nu > fastest * 1.001);
        string checkedOn = outside
            ? "This is outside the speeds the wing run was checked at: 6 to 30 knots in salt water at 15 °C. It can fail its wall check or not converge, and that shows only at the end." // COPY-1073
            : "The wing run was checked on the example wing at 3° in salt water at 15 °C. Another wing, angle or water can fail its checks or not converge."; // COPY-1074
        return string.Join(" ", [.. SpeedNotes(Points.Select(p => p.SpeedKnots), Experiment), checkedOn]);
    }

    private static StudioSolvePoint Point(byte[] source, SimReqScenarioPoint point, WaterRecord water)
    {
        point.Speed.TryToMps(out double speed);
        double? depth = !point.DepthExplicitUnknown && point.DepthRef is { } d && d.TryToMeters(out double meters) ? meters : null;
        // The load is not part of the case: two routes to one angle are one case.
        OperatingPoint At(double alpha) =>
            new(speed, DisciplinePresets.StandardAtmospherePa, depth, DisciplinePresets.RootLeadingEdgeDatum, alpha, null);
        if (point.TrimKind == "fixed_alpha") return new(point.Id, At(point.TrimValue.Value), false);

        double load = point.TrimValue.Unit == "N" ? point.TrimValue.Value : point.TrimValue.Value * GoalStateVersion.StandardGravity;
        var wing = new ProductWingMethod();
        var sections = Placement.Sections(source, wing.Settings.SectionEtas!, wing.Settings.SectionXs!, CancellationToken.None);
        double Lift(double alpha) => wing.Solve(sections, At(alpha), water, CancellationToken.None).Forces.Sum(f => Loads.Lift(f.Fx, f.Fz, alpha));
        // Lift is close to linear in the angle, so a third solve at the first answer leaves less than the 0.01 degree the case keeps.
        double Secant(double a, double b)
        {
            double la = Lift(a), lb = Lift(b);
            return a + (load - la) * (b - a) / (lb - la);
        }
        double first = Math.Clamp(Secant(0, 4), MinHoldAlphaDeg, MaxHoldAlphaDeg);
        double alpha = Math.Round(Secant(first, first + 0.5), 2);
        if (!(alpha >= MinHoldAlphaDeg && alpha <= MaxHoldAlphaDeg))
            throw new ContractError(AngleCode, string.Create(CultureInfo.InvariantCulture,
                $"Holding {load / GoalStateVersion.StandardGravity:0} kg at {speed / DisciplinePresets.KnotsToMps:0.#} knots needs an angle of about {alpha:0.0}° on this wing, outside the -4° to 10° Studio runs. Choose another speed, a lighter load or a fixed angle.")); // COPY-1075
        return new(point.Id, At(alpha), true);
    }
}
