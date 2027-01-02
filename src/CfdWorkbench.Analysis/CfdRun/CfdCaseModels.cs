using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using CfdWorkbench.Core;
using CfdWorkbench.Core.CfdRun;

namespace CfdWorkbench.Analysis.CfdRun;

/// <summary>
/// The typed case models the product runs, built from the open design. One builder for the CLI (<c>cfd-run emit|run</c>) and
/// the Desktop Run area, so both emit the same case for the same design, operating point and water (derive, don't store).
/// </summary>
public static class CfdCaseModels
{
    /// <summary>The qualified OpenFOAM ESI build in the WSL2 distro (ADR-0014; the solve's banner is checked against it).</summary>
    public static readonly CfdBackendPin OpenFoamPin = new("openfoam-esi", "v2512", "wsl2", "_bd2b6720-20260127", new string('0', 64), true);

    private static readonly CfdBackendPin Su2Pin = new("su2", "v8.5.0", "win-native", "su2-8.5.0", new string('0', 64), true);

    /// <summary>
    /// The 2D-section case recipe (CFD lens C2): <see cref="SectionMesh"/>, <see cref="SectionDomain"/>, Spalart-Allmaras fully
    /// turbulent, wall-resolved, the emitter's schemes. Bump it on any change to those, so a reference keyed to it stops matching.
    /// /2 (FR-066): the solve stops on the emitter's runTimeControl rule (residuals AND settled Cl and Cd), not SIMPLE residualControl.
    /// </summary>
    public const string SectionRecipe = "section-case/2";

    /// <summary>The 2D case's iteration cap: endTime. 'Converged' needs the stop rule (OpenFoamCaseEmitter.BuildStopRule) to end it before this.</summary>
    public const int SectionMaxIterations = 6000;

    /// <summary>The app's own iteration cap of a wing and its two half-band caps: the defaults of <see cref="TypedCaseModel"/>, which a check compares.</summary>
    public const int WingMaxIterations = 2000;
    internal const double ClHalfBand = 1e-3, CdHalfBand = 2e-4;

    /// <summary>
    /// The 2D case's mesh as built (CFD lens, pre-run review): the C-grid's wall-normal growth (SectionCase.NormalGrowth), and a
    /// first-cell centre of 1.4 um (first layer 2.8 um) so y+ max stays below 1 (run ee51b577 at 1.75 um measured 1.155; p95
    /// was then read as the max, before FR-069 measured it by area). 20 layers is the R3 count the gate measures.
    /// </summary>
    public static readonly MeshSettings SectionMesh = new(SurfaceLayers: 20, ExpansionRatio: SectionCase.NormalGrowth,
        FirstLayerHeightMeters: 1.4e-6, BaseCellSizeMeters: 0.05, RefinementLevel: 0, Mesher: MeshGenerator.SectionCGrid);

    /// <summary>
    /// The 3D wing case's structured mesh (FR-057, Ruling 327 D2): the product's own hexahedral mesh, a first-cell centre of
    /// 1.4 um (first layer 2.8 um, as the 2D case) growing by <see cref="StructuredWingMesh.Options.LayerGrowth"/>. Its station
    /// spacing is set from the first layer (aspect ratio), so this height is part of the mesh that passed checkMesh. Above 25 knots
    /// <see cref="WingRun"/> thins it (<see cref="StructuredWingMesh.FirstLayerHeightFor"/>).
    /// </summary>
    public static readonly MeshSettings StructuredMesh = new(SurfaceLayers: 20, ExpansionRatio: new StructuredWingMesh.Options().LayerGrowth,
        FirstLayerHeightMeters: 1.4e-6, BaseCellSizeMeters: 0.05, RefinementLevel: 0, Mesher: MeshGenerator.Structured);

    /// <summary>The 2D far field (CFD lens M1): a C of 50 chords, so the freestream far-field lift bias (about c / 2R) is near 1 %, not 4 % at 12 c.</summary>
    public static readonly DomainExtents SectionDomain = new(UpstreamChords: 50.0, DownstreamChords: 24.0, VerticalChords: 50.0);

    /// <summary>The 3D wing case of the accepted revision: the product's own reference (Sref, bRef, cRef) and the half-wing bounds.</summary>
    public static TypedCaseModel Wing(AuthoringSession session, CfdBackendKind backend, OperatingPoint op, WaterRecord water)
    {
        ArgumentNullException.ThrowIfNull(session);
        return Wing(session.Snapshot(), backend, op, water);
    }

    private static TypedCaseModel Wing(SessionView snapshot, CfdBackendKind backend, OperatingPoint op, WaterRecord water)
    {
        var parsed = FoilSource.Parse(snapshot.Source);
        var profiles = parsed.Authored().Assignments.Select(a => a.ProfileIdentity).ToArray();
        string evaluator = Evaluator.IdFor(snapshot.Source);
        var inputs = new RunInputs(snapshot.AcceptedId, snapshot.SurfaceHash, profiles, evaluator, "rule-a/1");
        var reference = new ProductWingMethod().Reference(snapshot.Source);
        double halfSpan = reference.BRef * 0.5;
        double rootChord = reference.CRef;
        var bounds = new WingBounds(0.0, rootChord, 0.0, halfSpan, -0.05 * rootChord, 0.05 * rootChord);
        var pin = backend == CfdBackendKind.OpenFoamEsi ? OpenFoamPin : Su2Pin;
        return new TypedCaseModel(inputs, reference, bounds, water, op, pin);
    }

    /// <summary>
    /// The unstructured 3D wing mesh settings for explicit <c>--experiment</c> runs on Gmsh, cfMesh or snappyHexMesh (Ruling 315):
    /// far-field cells 0.05 m halved 5 times on the wing, 20 boundary layers at 1.18 with a first-cell centre of 2.5 um.
    /// </summary>
    public static MeshSettings UnstructuredWingMesh(MeshGenerator mesher) => new(SurfaceLayers: 20, ExpansionRatio: 1.18,
        FirstLayerHeightMeters: 2.5e-6, BaseCellSizeMeters: 0.05, RefinementLevel: 5, Mesher: mesher);

    /// <summary>The mesh settings of a 3D wing at a point, on the named mesher: for the product's own two, the first cell that the speed, the water and the angle ask for.</summary>
    public static MeshSettings WingMesh(MeshGenerator mesher, OperatingPoint op, WaterRecord water)
    {
        ArgumentNullException.ThrowIfNull(op);
        ArgumentNullException.ThrowIfNull(water);
        return StructuredCase.Meshes(mesher)
            ? StructuredMesh with { Mesher = mesher, FirstLayerHeightMeters = StructuredWingMesh.FirstLayerHeightFor(op.Speed, water.Nu, op.AlphaDeg) }
            : UnstructuredWingMesh(mesher);
    }

    /// <summary>The plain name of a 3D wing mesher in user messages.</summary>
    public static string WingMesherDisplayName(MeshGenerator mesher) => mesher switch
    {
        MeshGenerator.Structured => "the structured mesh",
        MeshGenerator.Gmsh => "Gmsh",
        MeshGenerator.CfMesh => "cfMesh",
        MeshGenerator.SnappyHexMesh => "snappyHexMesh",
        _ => mesher.ToString()
    };

    /// <summary>The CLI <c>--mesher</c> option value for a 3D wing mesher.</summary>
    public static string WingMesherFlag(MeshGenerator mesher) => mesher switch
    {
        MeshGenerator.Structured => "structured",
        MeshGenerator.Gmsh => "gmsh",
        MeshGenerator.CfMesh => "cfmesh",
        MeshGenerator.SnappyHexMesh => "snappy",
        _ => mesher.ToString().ToLowerInvariant()
    };

    /// <summary>The warning shown whenever a 3D wing uses an unstructured mesher under <c>--experiment</c>; null for the structured route.</summary>
    public static string? WingMesherExperimentWarning(MeshGenerator mesher) => StructuredCase.Meshes(mesher)
        ? null
        : $"Experiment: {WingMesherDisplayName(mesher)} is not the route for a 3D wing. This mesher has not passed the mesh checks on a wing; the wing route is the structured mesh."; // COPY-2078

    /// <summary>
    /// The 3D wing case the product runs: <see cref="Wing"/> with the wing bounds read from the STL the pipeline stages, on
    /// <paramref name="mesh"/> or, by default, the mesh that passes the gate (<see cref="StructuredMesh"/>, FR-057).
    /// </summary>
    public static TypedCaseModel WingRun(AuthoringSession session, OperatingPoint op, WaterRecord water, MeshSettings? mesh = null,
        CfdBackendKind backend = CfdBackendKind.OpenFoamEsi)
    {
        var resolvedMesh = mesh ?? WingMesh(MeshGenerator.Structured, op, water);
        ArgumentNullException.ThrowIfNull(session);
        var snapshot = session.Snapshot();   // once: the bounds and the identity are of the same wing
        var stlForBounds = CfdCasePipelineService.WingStl(session, snapshot.AcceptedId, snapshot.Source, flatTip: StructuredCase.Meshes(resolvedMesh.Mesher));
        var wallTreatment = backend == CfdBackendKind.OpenFoamEsi
            && StructuredCase.Meshes(resolvedMesh.Mesher)
            && StructuredWingMesh.RequiresSpaldingWallLaw(op.Speed, water.Nu, op.AlphaDeg)
            ? WallTreatmentKind.SpaldingAllYPlus
            : WallTreatmentKind.WallResolved;
        return Wing(snapshot, backend, op, water) with
        {
            Bounds = BoundsOf(stlForBounds),
            Mesh = resolvedMesh,
            WallTreatment = wallTreatment
        };
    }

    /// <summary>What <paramref name="model"/> has in place of the app's own settings at its point; null when nothing. A 3D wing on another mesher has no settings of the app to differ from.</summary>
    public static CfdRunSettings? SettingsOf(TypedCaseModel model)
    {
        ArgumentNullException.ThrowIfNull(model);
        var mesh = model.EffectiveMesh;
        bool section = model.Section is not null, structured = mesh.Mesher == MeshGenerator.Structured;
        double cell = section ? SectionMesh.FirstLayerHeightMeters : structured ? StructuredWingMesh.FirstLayerHeightFor(model.Op.Speed, model.Water.Nu, model.Op.AlphaDeg) : mesh.FirstLayerHeightMeters;
        double vertical = (section ? SectionDomain : new DomainExtents()).VerticalChords;
        var given = new CfdRunSettings(
            model.MaxIterations == (section ? SectionMaxIterations : WingMaxIterations) ? null : model.MaxIterations,
            mesh.FirstLayerHeightMeters == cell ? null : mesh.FirstLayerHeightMeters,
            mesh.Study,
            model.EffectiveDomain.VerticalChords == vertical ? null : model.EffectiveDomain.VerticalChords,
            model.ClHalfBandCap == ClHalfBand ? null : model.ClHalfBandCap,
            model.CdHalfBandCap == CdHalfBand ? null : model.CdHalfBandCap);
        return given == new CfdRunSettings() ? null : given;
    }

    /// <summary>The case with the settings that a person gave, or that a run on record had.</summary>
    public static TypedCaseModel With(TypedCaseModel model, CfdRunSettings? given)
    {
        ArgumentNullException.ThrowIfNull(model);
        if (given is null) return model;
        if (given.FirstCellMeters is { } cell) model = model with { Mesh = model.EffectiveMesh with { FirstLayerHeightMeters = cell } };
        if (given.Study is { } study) model = model with { Mesh = model.EffectiveMesh with { Study = study } };
        if (given.VerticalChords is { } vertical) model = model with { Domain = model.EffectiveDomain with { VerticalChords = vertical } };
        return model with { MaxIterations = given.MaxIterations ?? model.MaxIterations, ClHalfBandCap = given.ClHalfBandCap ?? model.ClHalfBandCap, CdHalfBandCap = given.CdHalfBandCap ?? model.CdHalfBandCap };
    }

    private static WingBounds BoundsOf(StlExportResult stl)
    {
        var c = StlExport.Check(stl.Bytes);
        return new WingBounds(c.MinXMm / 1000.0, c.MaxXMm / 1000.0, c.MinYMm / 1000.0, c.MaxYMm / 1000.0, c.MinZMm / 1000.0, c.MaxZMm / 1000.0);
    }

    /// <summary>The structured wing case that <see cref="WingRun"/> makes at a saved run's conditions, from its record and its revision's bytes: for its mesh hash.</summary>
    internal static TypedCaseModel WingOf(CfdRunRecord run, byte[] source, CancellationToken cancellation = default) =>
        new(run.Inputs, run.Reference, BoundsOf(StlExport.Build(StructuredWingMesh.FlatTipLoftSource(source), "foil", 1, StlScope.Half, StlExport.PrintMm, cancellation)), run.Water, run.Op, run.BackendPin)
        {
            Mesh = WingMesh(MeshGenerator.Structured, run.Op, run.Water)
        };

    /// <summary>
    /// The 2D-section case (Ruling 317) of authored station <paramref name="station"/>: the station's .dat section
    /// (<see cref="CfdCasePipelineService.BuildSection"/>), its own reference (Aref = chord x depth, lRef = chord), bounds from
    /// the section, the section mesh on the C-grid, and up to <see cref="SectionMaxIterations"/> SIMPLE iterations.
    /// </summary>
    public static TypedCaseModel Section(AuthoringSession session, int station, OperatingPoint op, WaterRecord water)
    {
        var (section, _) = CfdCasePipelineService.BuildSection(session, station);
        var wing = Wing(session, CfdBackendKind.OpenFoamEsi, op, water);
        double c = section.ChordMeters, d = section.DepthMeters;
        return wing with
        {
            Section = section with { Recipe = SectionRecipe },
            Reference = new RunReference(c * d, d, c, wing.Reference.MomentDatum, wing.Reference.Axes),
            Bounds = new WingBounds(0.0, c, 0.0, d, section.Lower.Min(p => p.Y) * c, section.Upper.Max(p => p.Y) * c),
            Mesh = SectionMesh,
            Domain = SectionDomain,
            MaxIterations = SectionMaxIterations
        };
    }
}

/// <summary>
/// What a case folder holds in <c>cfdw-case.json</c>: its hashes, the settings that name a difference between two cases (FR-231),
/// and — only when a mesh was actually made in the folder — the passive <paramref name="Route"/> label (Security condition: nothing may be started because of it).
/// </summary>
public sealed record CfdCaseIdentity(
    string Backend, string Mesher, int MesherRevision, string SurfaceHash, double AlphaDeg, double SpeedMetersPerSecond, double TemperatureC,
    double SalinityGPerKg, WallTreatmentKind WallTreatment, double FirstLayerHeightMeters, string CaseModelHash, string MeshHash, string RunKey,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Route = null)
{
    public const string FileName = "cfdw-case.json";

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true, NewLine = "\n", Converters = { new JsonStringEnumConverter() } };

    /// <summary>The passive route label for a mesh that was made; never used to select or start an executable.</summary>
    public static string RouteLabel(MeshGenerator mesher) => mesher switch
    {
        MeshGenerator.Structured => "structured",
        MeshGenerator.Gmsh => "gmsh",
        MeshGenerator.CfMesh => "cfmesh",
        MeshGenerator.SnappyHexMesh => "snappy",
        MeshGenerator.SectionCGrid => "section-cgrid",
        MeshGenerator.ClosingTip => WingShapeDeviation.ClosingTipMesher,
        _ => mesher.ToString().ToLowerInvariant()
    };

    public static CfdCaseIdentity Of(CfdBackendKind backend, TypedCaseModel model, string? routeMade = null) => new(
        backend.ToString(), model.EffectiveMesh.Mesher.ToString(), TypedCaseModel.MesherRevision(model.EffectiveMesh.Mesher),
        model.Inputs.SurfaceHash, model.Op.AlphaDeg, model.Op.Speed, model.Water.TemperatureC, model.Water.SalinityGPerKg, model.WallTreatment,
        model.EffectiveMesh.FirstLayerHeightMeters, model.ComputeCaseModelHash(), model.ComputeMeshHash(), model.ComputeCaseKey(),
        routeMade);

    public static CfdCaseIdentity LegacySu2Of(TypedCaseModel model) => new(
        CfdBackendKind.Su2.ToString(), "none", TypedCaseModel.MesherRevision(model.EffectiveMesh.Mesher),
        model.Inputs.SurfaceHash, model.Op.AlphaDeg, model.Op.Speed, model.Water.TemperatureC, model.Water.SalinityGPerKg, model.WallTreatment,
        model.EffectiveMesh.FirstLayerHeightMeters, model.ComputeCaseModelHash(), model.ComputeMeshHash(), model.ComputeCaseKey(),
        Route: null);

    public string Text() => JsonSerializer.Serialize(this, Json);

    /// <summary>Null when the text is not a whole record.</summary>
    public static CfdCaseIdentity? Parse(string text)
    {
        try { return JsonSerializer.Deserialize<CfdCaseIdentity>(text, Json) is { RunKey: not null, MeshHash: not null, CaseModelHash: not null } read ? read : null; }
        catch (JsonException) { return null; }
    }

    /// <summary>What differs between this folder's case and the one the options describe, in words; empty when they are one case.</summary>
    public IReadOnlyList<string> DifferencesFrom(CfdCaseIdentity options)
    {
        var differences = new List<string>();
        void Differs<T>(string what, T folder, T now)
        {
            if (!EqualityComparer<T>.Default.Equals(folder, now)) differences.Add(string.Create(CultureInfo.InvariantCulture, $"{what} ({folder} in the folder, {now} here)"));
        }
        if (SurfaceHash != options.SurfaceHash) differences.Add("the design");
        Differs("the backend", Backend, options.Backend);
        Differs("the mesher", Mesher, options.Mesher);
        if (Route is not null && options.Route is not null) Differs("the route", Route, options.Route);
        if (Mesher == options.Mesher) Differs("the mesher's revision", MesherRevision, options.MesherRevision);
        Differs("the angle in degrees", AlphaDeg, options.AlphaDeg);
        Differs("the speed in m/s", SpeedMetersPerSecond, options.SpeedMetersPerSecond);
        Differs("the water temperature in C", TemperatureC, options.TemperatureC);
        Differs("the water salinity in g/kg", SalinityGPerKg, options.SalinityGPerKg);
        if (differences.Count == 0 && (CaseModelHash, MeshHash, RunKey) != (options.CaseModelHash, options.MeshHash, options.RunKey))
            differences.Add("a setting that this program version writes differently");
        return differences;
    }
}
