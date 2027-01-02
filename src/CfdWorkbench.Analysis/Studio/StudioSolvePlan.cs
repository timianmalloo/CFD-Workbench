using System.Globalization;
using CfdWorkbench.Analysis.CfdRun;
using CfdWorkbench.Core;
using CfdWorkbench.Core.CfdRun;
using CfdWorkbench.Core.Notebook;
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
    IReadOnlyList<FlowProfileStation> Stations, IReadOnlyList<StudioSolvePoint> Points, bool Experiment = false,
    MeshGenerator Mesher = MeshGenerator.Structured)
{
    /// <summary>
    /// The speeds Studio runs, in knots (Ruling 333 D1, Ruling 372): <see cref="MinTargetKnots"/> to <see cref="MaxPlainKnots"/> plainly
    /// (covered across 18–24.5 °C salt/fresh, -4°..+10° by <see cref="CheckedWingEnvelope.WarmWaterBase"/>); above that to <see cref="MaxKnots"/>
    /// only as a stated experiment (within <see cref="RunSetupRefusals.ActiveEnvelope"/>); from <see cref="MinKnots"/> to <see cref="MinTargetKnots"/>
    /// with a note; any other speed is refused.
    /// </summary>
    public const double MinKnots = 6.0, MinTargetKnots = 8.0, MaxPlainKnots = 25.0, MaxKnots = 30.0, CheckedCelsius = 15.0;

    /// <summary>The flag that makes a speed above <see cref="MaxPlainKnots"/> a stated experiment. Only the flag sets it; words may only stage it.</summary>
    public const string ExperimentCommand = "/solve --experiment";

    /// <summary>The setup's defaults, and the only values the wing run has: they are part of the case, not settings of it.</summary>
    public const int SurfaceInterval = 500, EstimatedMinutesPerPoint = SolveTimeEstimate.MinutesPerPoint;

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
        // The validator has refused a temperature outside the table, so the water is there.
        var water = TryWater(doc.Physics.WaterKind, doc.Physics.WaterTemp)!;
        foreach (var scenario in doc.Scenarios)
            if (scenario.Speed.TryToMps(out double mps) &&
                SpeedRefusal(mps / DisciplinePresets.KnotsToMps, RefusalAlphaDeg(scenario.TrimKind, scenario.TrimValue.Value), experiment, water) is { } refusal)
                throw new ContractError(SpeedCode, refusal);
        if (doc.Execution.PressureArm != "cpu_gamg")
            throw new ContractError(SettingCode, "The graphics-card solver is not connected to Studio yet. Type /solve --arm cpu to set the run up for the processor."); // COPY-1071

        // Two scenarios at one speed and angle are one case: the second would end hours later as a run that already exists.
        var points = doc.Scenarios.Select(p => Point(snapshot.Source, p, water)).DistinctBy(p => p.Op).ToArray();
        // FR-136: re-check held-load points now that Point has resolved their angle, before staging.
        foreach (var point in points)
            if (point.AngleFromLoad &&
                RunSetupRefusals.SpeedRefusal(point.Op.Speed, water, SpeedUnit.Knots, point.Op.AlphaDeg) is { } solvedRefusal)
                throw new ContractError(SpeedCode, solvedRefusal);
        var (v, wing) = (doc.Verification, CfdCaseModels.Wing(session, CfdBackendKind.OpenFoamEsi, points[0].Op, water));
        MeshGenerator? mesher = v.Mesher switch
        {
            "structured" => MeshGenerator.Structured,
            "gmsh" => MeshGenerator.Gmsh,
            "cfmesh" => MeshGenerator.CfMesh,
            "snappy" => MeshGenerator.SnappyHexMesh,
            _ => null
        };
        if (mesher is { } chosen && chosen != MeshGenerator.Structured && !experiment)
        {
            string mesherLabel = CfdCaseModels.WingMesherDisplayName(chosen);
            throw new ContractError(SettingCode,
                $"Studio does not run {mesherLabel} on a wing as a result: {mesherLabel} is not the route for a 3D wing, which uses the structured mesh. Type {ExperimentCommand} to try it as an experiment, or /solve to use the structured mesh."); // COPY-2079
        }
        double expectedYPlusP95Max = mesher == MeshGenerator.Structured && points.Any(p => StructuredWingMesh.RequiresSpaldingWallLaw(p.Op.Speed, water.Nu, p.Op.AlphaDeg))
            ? MeshGateEvaluator.SpaldingYPlusP95Limit
            : MeshGateEvaluator.WallResolvedYPlusP95Limit;
        bool loadPromotedToSpalding = expectedYPlusP95Max == MeshGateEvaluator.SpaldingYPlusP95Limit
            && points.Any(p => p.AngleFromLoad)
            && !doc.Scenarios.Any(s => s.Speed.TryToMps(out double mps) &&
                StructuredWingMesh.RequiresSpaldingWallLaw(mps, water.Nu, RefusalAlphaDeg(s.TrimKind, s.TrimValue.Value)));
        bool validYPlusTarget = v.YPlusP95Max == expectedYPlusP95Max
            || (loadPromotedToSpalding && v.YPlusP95Max == MeshGateEvaluator.WallResolvedYPlusP95Limit);
        if (doc.Physics.Regime != SimReqDocument.SteadyRansSpalartAllmaras || mesher is null || v.Density != "standard" ||
            !validYPlusTarget || v.ClHalfBand != wing.ClHalfBandCap || v.CdHalfBand != wing.CdHalfBandCap ||
            v.MaxIterations != wing.MaxIterations || doc.Execution.InSituInterval != SurfaceInterval)
            throw new ContractError(SettingCode, "This setup asks for solver or mesh settings the wing run does not have. Type /solve to make a new one."); // COPY-1072
        var stations = FoilSource.Parse(snapshot.Source).Authored().Assignments.Select(a => new FlowProfileStation(a.Eta, a.ProfileName)).ToArray();
        return new(snapshot.AcceptedId, snapshot.SurfaceHash, water, Placement.TipOf(snapshot.Source).HalfSpanMeters, stations, points, experiment, mesher.Value);
    }

    /// <summary>The speed as Studio shows it, to one decimal: the speed rule reads this, so 5.96 knots (shown 6) runs and 25.06 (shown 25.1) does not.</summary>
    public static double ShownKnots(double knots) => double.Parse(ShownText(knots), CultureInfo.InvariantCulture);

    private static string ShownText(double knots) => knots.ToString("0.#", CultureInfo.InvariantCulture);

    /// <summary>The water a setup states, from the water table; null when the kind or temperature is missing or outside the table.</summary>
    public static WaterRecord? TryWater(string? waterKind, FoilReqQty? waterTemp)
    {
        if (waterKind is null || waterTemp is null || !waterTemp.TryToCelsius(out double celsius) || celsius is not (>= 0 and <= 50)) return null;
        return WaterTable.At(celsius, waterKind == "ittc_seawater" ? OperatingPoints.SaltSalinityGPerKg : 0.0);
    }

    /// <summary>
    /// FR-172: the setup answer the <c>--water</c>, <c>--water-temp</c> and <c>--depth</c> flags give, in the words the setup reads, the same
    /// in the window and the console: "fresh water at 18 C, 0.45 m deep". A temperature alone leaves the water kind unchanged.
    /// <paramref name="depthUnknownWhenUnstated"/> says "the depth is unknown" for a missing depth. Null when
    /// nothing is said.
    /// </summary>
    public static string? WaterAnswer(bool? fresh, double? waterTempC, double? depthMeters, bool depthUnknownWhenUnstated = false)
    {
        var parts = new List<string>(2);
        if (fresh is { } isFresh)
            parts.Add((isFresh ? "fresh" : "salt") + (waterTempC is { } c ? string.Create(CultureInfo.InvariantCulture, $" water at {c:R} C") : " water"));
        else if (waterTempC is { } temperature)
            parts.Add(string.Create(CultureInfo.InvariantCulture, $"{temperature:R} C"));
        if (depthMeters is { } m) parts.Add(string.Create(CultureInfo.InvariantCulture, $"{m:R} m deep"));
        else if (depthUnknownWhenUnstated) parts.Add("the depth is unknown");
        return parts.Count == 0 ? null : string.Join(", ", parts);
    }

    /// <summary>
    /// FR-172: the echo of the stated water and depth, with units and what the depth is for, the same in both clients; null when none is
    /// stated. The 3D wing case is a half wing on a symmetry plane with no water surface, so the depth feeds the cavitation check only.
    /// </summary>
    public static string? WaterEcho(bool? fresh, double? waterTempC, double? depthMeters)
    {
        var parts = new List<string>(2);
        if (fresh is { } isFresh)
            parts.Add((isFresh ? "fresh" : "salt") + " water"
                + (waterTempC is { } c ? string.Create(CultureInfo.InvariantCulture, $" at {c:0.#} °C") : ""));
        else if (waterTempC is { } temperature)
            parts.Add(string.Create(CultureInfo.InvariantCulture, $"water temperature {temperature:0.#} °C"));
        if (depthMeters is { } m)
            parts.Add(string.Create(CultureInfo.InvariantCulture, $"depth {m:0.###} m, used for the cavitation check; the half-wing solve has no water surface"));
        return parts.Count == 0 ? null : "From the command: " + string.Join("; ", parts) + ".";
    }

    /// <summary>The angle the setup refusal reads for a trim during the grill, in degrees: a fixed angle as stated; a held load has no
    /// stated angle before the lattice solves, so it starts at <see cref="HeldLoadRefusalAlphaDeg"/> and is re-checked in <see cref="From"/>
    /// once <see cref="Point"/> resolves <see cref="OperatingPoint.AlphaDeg"/> (FR-136).</summary>
    public static double RefusalAlphaDeg(string trimKind, double trimValue) =>
        trimKind == "fixed_alpha" ? trimValue : HeldLoadRefusalAlphaDeg;

    /// <summary>The angle a held load is checked at when setting up: 3° or less, so the full limit.</summary>
    public const double HeldLoadRefusalAlphaDeg = RunSetupRefusals.FullLimitAlphaDeg;

    /// <summary>The first speed refusal of a draft's points, or null (Studio's reply and the console): a draft's trims are one for all
    /// points or one for each, in the same order. A speed that cannot be read gives <see cref="double.NaN"/>, which the speed rule refuses.</summary>
    public static string? FirstSpeedRefusal(IReadOnlyList<FoilReqQty> speeds, IReadOnlyList<StudioSimReqTrim> trims, bool experiment, WaterRecord? water)
    {
        for (int i = 0; i < speeds.Count; i++)
        {
            double knots = speeds[i].TryToMps(out double mps) ? mps / DisciplinePresets.KnotsToMps : double.NaN;
            // Trims are not asked for yet while the speeds are: a missing trim is checked at the full limit.
            var trim = trims.Count == 0 ? null : trims.Count == 1 ? trims[0] : i < trims.Count ? trims[i] : null;
            double alpha = trim is null ? HeldLoadRefusalAlphaDeg : RefusalAlphaDeg(trim.Kind, trim.Value.Value);
            if (SpeedRefusal(knots, alpha, experiment, water) is { } refusal) return refusal;
        }
        return null;
    }

    /// <summary>Why Studio does not run <paramref name="knots"/>, by name, or null when it does (D1). With the stated
    /// <paramref name="water"/>, a speed over the setup limit (<see cref="RunSetupRefusals.SpeedRefusal"/>, Ruling 342) is refused too,
    /// before the experiment rule, because the flag does not unlock it; null water leaves that refusal to the plan.</summary>
    public static string? SpeedRefusal(double knots, double alphaDeg, bool experiment, WaterRecord? water = null)
    {
        double shown = ShownKnots(knots);
        if (shown is < MinKnots or > MaxKnots)
            return $"Studio does not run {ShownText(knots)} knots: the wing run is checked from 6 to 30 knots. Choose a speed in that range."; // COPY-1100
        if (water is not null && RunSetupRefusals.SpeedRefusal(knots * DisciplinePresets.KnotsToMps, water, SpeedUnit.Knots, alphaDeg) is { } tooWarm)
            return tooWarm;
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
        return CfdCaseModels.WingRun(session, point.Op, Water, Mesher == MeshGenerator.Structured ? null : CfdCaseModels.UnstructuredWingMesh(Mesher));
    }

    /// <summary>What reads <paramref name="model"/>'s flow from its case directory, while it solves and after.</summary>
    public FlowExtractionRequest FlowRequest(TypedCaseModel model, string runId, string caseDirectory) => new(
        caseDirectory, runId, AcceptedId, SurfaceHash, model.ComputeMeshHash(), HalfSpanMeters, model.Op.Speed, model.Op.AlphaDeg,
        Water.Rho, Water.Pv, model.Op.HRef, MeshGateEvaluator.YPlusMaxLimitFor(model.WallTreatment), Stations, model.BackendPin.Version, "Spalart-Allmaras") { WallTreatment = model.WallTreatment };

    /// <summary>What the wing run has been checked on, beside the plan's points: always said, because the open foil is rarely one of the two reference wings (Ruling 372).</summary>
    public string CheckedOn()
    {
        // Every point reaching CheckedOn is already inside WarmWaterBase (-4°..+10°, X <= 1.4258e7 m^-1), which is measured up to 25 kn on
        // example and tapered (Ruling 372). Above 25 kn (--experiment in cool water), only 3° in 15 °C salt has measured evidence.
        bool experimentAbove3 = Points.Any(p => ShownKnots(p.SpeedKnots) > MaxPlainKnots && Math.Abs(p.Op.AlphaDeg) > RunSetupRefusals.FullLimitAlphaDeg);
        string checkedOn = experimentAbove3
            ? "Above 25 knots, the wing run was checked on two reference wings at 3° in salt water at 15 °C only. Another angle, water, or wing shape above 25 knots can fail its mesh or wall checks, or not reach the convergence target, and that shows only at the end." // COPY-1558
            : "The wing run was checked on the example and tapered wings up to 25 knots, from -4° to 10°, in salt and fresh water up to 24.5 °C. Another wing shape or condition can still fail its mesh or wall checks, or not reach the convergence target."; // COPY-1557
        var parts = new List<string>(4);
        if (CfdCaseModels.WingMesherExperimentWarning(Mesher) is { } mesherWarning) parts.Add(mesherWarning);
        parts.AddRange(SpeedNotes(Points.Select(p => p.SpeedKnots), Experiment));
        parts.Add(checkedOn);
        return string.Join(" ", parts);
    }

    /// <summary>The highest angle with evidence on the thin wall layer: FR-084b at 6° (Ruling 343 item 4).</summary>
    public const double MaxMeasuredThinCellAlphaDeg = 6.0;

    /// <summary>Whether the wing run's mesh takes the thinner first cell at this speed and water (<see cref="StructuredWingMesh.FirstLayerHeightFor"/>):
    /// its first cell is thinner than the one it takes at rest.</summary>
    internal static bool TakesThinCell(double speed, WaterRecord water) =>
        StructuredWingMesh.FirstLayerHeightFor(speed, water.Nu) < StructuredWingMesh.FirstLayerHeightFor(0, water.Nu);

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
