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
    IReadOnlyList<FlowProfileStation> Stations, IReadOnlyList<StudioSolvePoint> Points)
{
    /// <summary>The speeds the wing run has been checked at (FR-077), in knots, and the salt water it was checked in.</summary>
    public const double MinCheckedKnots = 6.0, MaxCheckedKnots = 30.0, CheckedCelsius = 15.0;

    /// <summary>The setup's defaults, and the only values the wing run has: they are part of the case, not settings of it.</summary>
    public const int SurfaceInterval = 500, EstimatedMinutesPerPoint = 90;

    /// <summary>A load that needs an angle outside this is refused: the lattice that finds the angle has no stall.</summary>
    public const double MinHoldAlphaDeg = -4.0, MaxHoldAlphaDeg = 10.0;

    public const string SettingCode = "STU-SOLVE-SETTING", AngleCode = "STU-SOLVE-ANGLE", ChangedCode = "STU-SOLVE-CHANGED";

    /// <summary>The plan of <paramref name="doc"/> on the accepted revision. Throws a <see cref="ContractError"/> whose reason says what to change.</summary>
    public static StudioSolvePlan From(AuthoringSession session, SimReqDocument doc)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(doc);
        var snapshot = session.Snapshot();
        if (SimReqValidator.Validate(doc, snapshot.SurfaceHash).Findings.FirstOrDefault(f => f.Severity == "error") is { } finding)
            throw new ContractError(finding.Code, finding.Message);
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
        return new(snapshot.AcceptedId, snapshot.SurfaceHash, water, Placement.TipOf(snapshot.Source).HalfSpanMeters, stations, points);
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
        // The shown precision decides: 5.96 knots reads as 6.0. The wall layer is sized for speed over viscosity, so warm or fresh water
        // at 30 knots is further out than 30 knots in the checked water.
        double fastest = MaxCheckedKnots * DisciplinePresets.KnotsToMps / WaterTable.At(CheckedCelsius, OperatingPoints.SaltSalinityGPerKg).Nu;
        bool outside = Points.Any(p => Math.Round(p.SpeedKnots, 1) is < MinCheckedKnots or > MaxCheckedKnots || p.Op.Speed / Water.Nu > fastest * 1.001);
        return outside
            ? "This is outside the speeds the wing run was checked at: 6 to 30 knots in salt water at 15 °C. It can fail its wall check or not converge, and that shows only at the end." // COPY-1073
            : "The wing run was checked on the example wing at 3° in salt water at 15 °C. Another wing, angle or water can fail its checks or not converge."; // COPY-1074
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
