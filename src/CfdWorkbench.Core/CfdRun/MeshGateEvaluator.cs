using System.Globalization;

namespace CfdWorkbench.Core.CfdRun;

public enum MeshKind { UnstructuredOpenFoam, Structured }

public sealed record MeshMetrics(
    double MinCellVolume,
    int InvalidFaces,
    int ZeroAreaFaces,
    int OpenCells,
    int FailedCheckMeshCount,
    double MaxNonOrthogonalityDeg,
    double MaxInternalSkewness,
    double MaxBoundarySkewness,
    double MinCellDeterminantLayer,
    double MinCellDeterminantCore,
    double? MinStructuredDeterminant,
    double? MeanStructuredDeterminant,
    double UpstreamChords,
    double DownstreamChords,
    double LayerExpansionRatio,
    double LayerCoverage20PlusFraction,
    double LayerCoverage10PlusFraction,
    IReadOnlyList<RegionLayerCoverage> RegionCoverage,
    double? YPlusMin,
    double? YPlusP95,
    double? YPlusMax,
    int? WallFunctionLayerPoints,
    double MinFaceWeight = double.NaN,
    IReadOnlyList<string>? FailedCheckNames = null,
    bool DeterminantSplitComputed = false,
    WingGeometryDeviation? Geometry = null,
    string? YPlusP95Basis = null);

public sealed record MeshGateOptions(
    WallTreatmentKind WallTreatment = WallTreatmentKind.WallResolved,
    MeshKind MeshKind = MeshKind.UnstructuredOpenFoam,
    bool FieldIsStationary = true,
    bool WallFunctionFeasible = false);

/// <summary>
/// Pure DR-F3-1 A / DR-F2-3 / DR-F2-6 / ITTC 7.5-03-02-03 mesh quality gate evaluator
/// (docs/design/cfd-run-pipeline.md §5). Evaluates every threshold and reports every failing measure
/// with observed value and exact threshold so failing meshes stop cleanly before Solving.
/// </summary>
public static class MeshGateEvaluator
{
    /// <summary>
    /// Explicit positive version of the mesh-gate rule set (FR-122). Version 0 denotes legacy records saved before
    /// evaluator versioning; version 2 covered Ruling 315 R1-R5; version 3 adds Ruling 363 SpaldingAllYPlus stationary y+ thresholds.
    /// Version 4 takes the domain extents in root chords, not in wing patch X extents (Rulings 375 and 379).
    /// Version 5 takes them in the wing's largest section chord (Ruling 383, G-09).
    /// </summary>
    public const int CurrentEvaluatorVersion = 5;

    /// <summary>Alias for <see cref="CurrentEvaluatorVersion"/>.</summary>
    public const int EvaluatorVersion = CurrentEvaluatorVersion;

    public const double MaxNonOrthogonalityLimitDeg = 70.0;
    public const double MaxInternalSkewnessLimit = 4.0;
    public const double MaxBoundarySkewnessLimit = 20.0;
    public const double MinOpenFoamDeterminantLimit = 0.001;
    public const double MinStructuredLocalDeterminantLimit = 0.15;
    public const double MinStructuredBulkDeterminantLimit = 0.30;
    public const double MinUpstreamChordsLimit = 10.0;
    public const double MinDownstreamChordsLimit = 20.0;
    public const double MaxLayerExpansionRatioLimit = 1.2;
    public const double MinLayer20CoverageFraction = 0.95;
    public const double MinLayer10CoverageFraction = 1.0;
    public const double WallResolvedYPlusP95Limit = 1.0;
    public const double WallResolvedYPlusMaxLimit = 2.0;
    public const double SpaldingYPlusP95Limit = 2.0;
    public const double SpaldingYPlusMaxLimit = 3.5;

    public static double YPlusP95LimitFor(WallTreatmentKind wallTreatment) =>
        wallTreatment == WallTreatmentKind.SpaldingAllYPlus ? SpaldingYPlusP95Limit : WallResolvedYPlusP95Limit;

    public static double YPlusMaxLimitFor(WallTreatmentKind wallTreatment) =>
        wallTreatment == WallTreatmentKind.SpaldingAllYPlus ? SpaldingYPlusMaxLimit : WallResolvedYPlusMaxLimit;
    public const double WallFunctionYPlusMinLimit = 30.0;
    public const double WallFunctionYPlusMaxLimit = 100.0;
    public const int WallFunctionMinLayerPoints = 15;
    public const double MinFaceWeightLimit = 0.05;
    public const double MaxWingAreaDeviationFraction = 0.01;
    public const double MaxWingBoxAxisDeviationMeters = 0.0003;

    public const string ScreenOnlyLabel = "mesh screen — not the y+ gate (awaiting stationary field)";

    public static MeshGateResult EvaluateMeshGate(MeshMetrics metrics, MeshGateOptions options)
    {
        ArgumentNullException.ThrowIfNull(metrics);
        ArgumentNullException.ThrowIfNull(options);

        var failures = new List<MeshGateFailure>();
        string branch = options.WallTreatment switch
        {
            WallTreatmentKind.WallFunction => "wall-function",
            WallTreatmentKind.SpaldingAllYPlus => "spalding-all-yplus",
            _ => "wall-resolved"
        };

        // 1. Validity: positive volumes & topology
        if (!double.IsFinite(metrics.MinCellVolume) || metrics.MinCellVolume <= 0.0)
            failures.Add(Fail("MinCellVolume", metrics.MinCellVolume, 0.0, "Minimum cell volume must be strictly positive."));
        if (metrics.InvalidFaces != 0)
            failures.Add(Fail("InvalidFaces", metrics.InvalidFaces, 0.0, "Mesh contains invalid faces."));
        if (metrics.ZeroAreaFaces != 0)
            failures.Add(Fail("ZeroAreaFaces", metrics.ZeroAreaFaces, 0.0, "Mesh contains zero-area faces."));
        if (metrics.OpenCells != 0)
            failures.Add(Fail("OpenCells", metrics.OpenCells, 0.0, "Mesh contains open cells."));
        // R1 (Ruling 315, DR-F3-1 A; lens F1): the failed checks are recorded by name. Only the small-determinant and
        // concave-cell checks are report-only on a layered mesh; any other failed check fails, named or not.
        int reportOnly = (metrics.FailedCheckNames ?? []).Count(IsReportOnlyCheck);
        if (metrics.FailedCheckMeshCount - reportOnly != 0)
            failures.Add(Fail("FailedCheckMeshCount", metrics.FailedCheckMeshCount - reportOnly, 0.0,
                string.Create(CultureInfo.InvariantCulture, $"checkMesh reported {metrics.FailedCheckMeshCount - reportOnly} failed check(s) that are not report-only.")));
        if (!double.IsFinite(metrics.MinFaceWeight) || metrics.MinFaceWeight < MinFaceWeightLimit)
            failures.Add(Fail("MinFaceWeight", metrics.MinFaceWeight, MinFaceWeightLimit,
                string.Create(CultureInfo.InvariantCulture, $"Minimum face interpolation weight {metrics.MinFaceWeight:G6} is below {MinFaceWeightLimit:G6}.")));

        // 2. Non-orthogonality & skewness (DR-F3-1 A)
        if (!double.IsFinite(metrics.MaxNonOrthogonalityDeg) || metrics.MaxNonOrthogonalityDeg > MaxNonOrthogonalityLimitDeg)
            failures.Add(Fail("MaxNonOrthogonalityDeg", metrics.MaxNonOrthogonalityDeg, MaxNonOrthogonalityLimitDeg,
                string.Create(CultureInfo.InvariantCulture, $"Max non-orthogonality {metrics.MaxNonOrthogonalityDeg:0.##} deg exceeds {MaxNonOrthogonalityLimitDeg:0.##} deg.")));
        if (!double.IsFinite(metrics.MaxInternalSkewness) || metrics.MaxInternalSkewness > MaxInternalSkewnessLimit)
            failures.Add(Fail("MaxInternalSkewness", metrics.MaxInternalSkewness, MaxInternalSkewnessLimit,
                string.Create(CultureInfo.InvariantCulture, $"Max internal skewness {metrics.MaxInternalSkewness:0.##} exceeds {MaxInternalSkewnessLimit:0.##}.")));
        if (!double.IsFinite(metrics.MaxBoundarySkewness) || metrics.MaxBoundarySkewness > MaxBoundarySkewnessLimit)
            failures.Add(Fail("MaxBoundarySkewness", metrics.MaxBoundarySkewness, MaxBoundarySkewnessLimit,
                string.Create(CultureInfo.InvariantCulture, $"Max boundary skewness {metrics.MaxBoundarySkewness:0.##} exceeds {MaxBoundarySkewnessLimit:0.##}.")));

        // 3. Cell determinant (R2, Ruling 315): reported by layer and core cells, not gated on an unstructured mesh
        // (SPIKE-03: thin prisms fail 0.001 by construction).

        if (options.MeshKind == MeshKind.Structured)
        {
            double minDet = metrics.MinStructuredDeterminant ?? double.NaN;
            double meanDet = metrics.MeanStructuredDeterminant ?? double.NaN;
            if (!double.IsFinite(minDet) || minDet < MinStructuredLocalDeterminantLimit)
                failures.Add(Fail("MinStructuredDeterminant", minDet, MinStructuredLocalDeterminantLimit,
                    "Structured local cell determinant must be >= 0.15."));
            if (!double.IsFinite(meanDet) || meanDet <= MinStructuredBulkDeterminantLimit)
                failures.Add(Fail("MeanStructuredDeterminant", meanDet, MinStructuredBulkDeterminantLimit,
                    "Structured bulk cell determinant must be > 0.30."));
        }

        // 4. Domain extents & layer expansion (ITTC 7.5-03-02-03)
        if (!double.IsFinite(metrics.UpstreamChords) || metrics.UpstreamChords < MinUpstreamChordsLimit)
            failures.Add(Fail("UpstreamChords", metrics.UpstreamChords, MinUpstreamChordsLimit,
                "Upstream domain extent must be >= 10 chords."));
        if (!double.IsFinite(metrics.DownstreamChords) || metrics.DownstreamChords < MinDownstreamChordsLimit)
            failures.Add(Fail("DownstreamChords", metrics.DownstreamChords, MinDownstreamChordsLimit,
                "Downstream domain extent must be >= 20 chords."));
        if (!double.IsFinite(metrics.LayerExpansionRatio) || metrics.LayerExpansionRatio > MaxLayerExpansionRatioLimit)
            failures.Add(Fail("LayerExpansionRatio", metrics.LayerExpansionRatio, MaxLayerExpansionRatioLimit,
                "Boundary-layer expansion ratio must be <= 1.2."));

        // 5. Layer coverage (DR-F2-3: >= 20 layers on >= 95% AND >= 10 layers on 100%)
        if (!double.IsFinite(metrics.LayerCoverage20PlusFraction) || metrics.LayerCoverage20PlusFraction < MinLayer20CoverageFraction)
            failures.Add(Fail("LayerCoverage20PlusFraction", metrics.LayerCoverage20PlusFraction, MinLayer20CoverageFraction,
                "At least 95% of wing faces must carry >= 20 prism layers."));
        if (!double.IsFinite(metrics.LayerCoverage10PlusFraction) || metrics.LayerCoverage10PlusFraction < MinLayer10CoverageFraction)
            failures.Add(Fail("LayerCoverage10PlusFraction", metrics.LayerCoverage10PlusFraction, MinLayer10CoverageFraction,
                "100% of wing faces must carry >= 10 prism layers."));

        // R3 (Ruling 315): the per-region check must measure something; no region, or a region with no faces, fails.
        if (metrics.RegionCoverage is not { Count: > 0 })
            failures.Add(Fail("RegionCoverage", double.NaN, 1, "Layer coverage per region (leading edge, trailing edge, tip, root) was not measured."));
        foreach (var region in metrics.RegionCoverage ?? [])
        {
            if (region.Faces <= 0)
                failures.Add(Fail($"Region:{region.Region}:Faces", double.NaN, 1, $"Region '{region.Region}' has no measured faces."));
            else if (!double.IsFinite(region.FractionAtLeast10) || region.FractionAtLeast10 < MinLayer10CoverageFraction)
                failures.Add(Fail($"Region:{region.Region}:FractionAtLeast10", region.FractionAtLeast10, MinLayer10CoverageFraction,
                    $"Region '{region.Region}' has faces with fewer than 10 layers."));
        }

        // R5 (Ruling 315): the meshed wing against the staged STL, area within 1 % and each bounding-box side within 0.3 mm.
        if (metrics.Geometry is not { } geo)
            failures.Add(Fail("WingGeometry", double.NaN, 0, "The wing patch was not compared with the STL (area and bounding box)."));
        else
        {
            if (!double.IsFinite(geo.AreaDeviationFraction) || Math.Abs(geo.AreaDeviationFraction) > MaxWingAreaDeviationFraction)
                failures.Add(Fail("WingAreaDeviationFraction", geo.AreaDeviationFraction, MaxWingAreaDeviationFraction,
                    string.Create(CultureInfo.InvariantCulture, $"Wing patch area differs from the STL by {geo.AreaDeviationFraction:P2}; the limit is 1 %.")));
            if (!double.IsFinite(geo.MaxAxisDeviationMeters) || geo.MaxAxisDeviationMeters > MaxWingBoxAxisDeviationMeters)
                failures.Add(Fail("WingBoxAxisDeviationMeters", geo.MaxAxisDeviationMeters, MaxWingBoxAxisDeviationMeters,
                    string.Create(CultureInfo.InvariantCulture, $"Wing patch bounding box differs from the STL by {geo.MaxAxisDeviationMeters * 1000:0.###} mm; the limit is 0.3 mm.")));
        }

        // 6. Stationary y+ gate (DR-F2-3); pre-stationary is marked IsScreenOnly = true.
        bool isScreenOnly = !options.FieldIsStationary;
        if (options.FieldIsStationary)
        {
            if (options.WallTreatment == WallTreatmentKind.WallResolved)
            {
                if (metrics.YPlusP95 is { } p95)
                {
                    if (!double.IsFinite(p95) || p95 > WallResolvedYPlusP95Limit)
                        failures.Add(Fail("YPlusP95", p95, WallResolvedYPlusP95Limit,
                            string.Create(CultureInfo.InvariantCulture, $"Wall-resolved y+ p95 ({p95:0.###}) exceeds {WallResolvedYPlusP95Limit:0.#}.")));
                }
                else
                {
                    failures.Add(Fail("YPlusP95", double.NaN, WallResolvedYPlusP95Limit, "Stationary wall-resolved y+ p95 is missing."));
                }

                if (metrics.YPlusMax is { } ymax)
                {
                    if (!double.IsFinite(ymax) || ymax > WallResolvedYPlusMaxLimit)
                        failures.Add(Fail("YPlusMax", ymax, WallResolvedYPlusMaxLimit,
                            string.Create(CultureInfo.InvariantCulture, $"Wall-resolved y+ max ({ymax:0.###}) exceeds {WallResolvedYPlusMaxLimit:0.#}.")));
                }
                else
                {
                    failures.Add(Fail("YPlusMax", double.NaN, WallResolvedYPlusMaxLimit, "Stationary wall-resolved y+ max is missing."));
                }
            }
            else if (options.WallTreatment == WallTreatmentKind.SpaldingAllYPlus)
            {
                if (metrics.YPlusP95 is { } p95)
                {
                    if (!double.IsFinite(p95) || p95 > SpaldingYPlusP95Limit)
                        failures.Add(Fail("YPlusP95", p95, SpaldingYPlusP95Limit,
                            string.Create(CultureInfo.InvariantCulture, $"Spalding wall-law y+ p95 ({p95:0.###}) exceeds {SpaldingYPlusP95Limit:0.#}.")));
                }
                else
                {
                    failures.Add(Fail("YPlusP95", double.NaN, SpaldingYPlusP95Limit, "Stationary Spalding wall-law y+ p95 is missing."));
                }

                if (metrics.YPlusMax is { } ymax)
                {
                    if (!double.IsFinite(ymax) || ymax > SpaldingYPlusMaxLimit)
                        failures.Add(Fail("YPlusMax", ymax, SpaldingYPlusMaxLimit,
                            string.Create(CultureInfo.InvariantCulture, $"Spalding wall-law y+ max ({ymax:0.###}) exceeds {SpaldingYPlusMaxLimit:0.#}.")));
                }
                else
                {
                    failures.Add(Fail("YPlusMax", double.NaN, SpaldingYPlusMaxLimit, "Stationary Spalding wall-law y+ max is missing."));
                }
            }
            else
            {
                if (!options.WallFunctionFeasible)
                    failures.Add(Fail("WallFunctionFeasible", 0.0, 1.0, "Wall-function branch is not feasible for this Reynolds number / chord (DR-F2-3)."));
                double yMin = metrics.YPlusMin ?? double.NaN;
                double yMax = metrics.YPlusMax ?? double.PositiveInfinity;
                double pts = metrics.WallFunctionLayerPoints ?? double.NaN;
                if (!double.IsFinite(yMin) || yMin < WallFunctionYPlusMinLimit)
                    failures.Add(Fail("YPlusMin", yMin, WallFunctionYPlusMinLimit, "Wall-function y+ min must be >= 30."));
                if (!double.IsFinite(yMax) || yMax > WallFunctionYPlusMaxLimit)
                    failures.Add(Fail("YPlusMax", yMax, WallFunctionYPlusMaxLimit, "Wall-function y+ max must be <= 100."));
                if (!(pts >= WallFunctionMinLayerPoints))
                    failures.Add(Fail("WallFunctionLayerPoints", pts, WallFunctionMinLayerPoints, "Wall-function branch requires >= 15 layer points."));
            }
        }

        return new MeshGateResult(
            Passed: failures.Count == 0,
            Branch: branch,
            MaxNonOrthogonalityDeg: Measured(metrics.MaxNonOrthogonalityDeg),
            MaxInternalSkewness: Measured(metrics.MaxInternalSkewness),
            MaxBoundarySkewness: Measured(metrics.MaxBoundarySkewness),
            MinCellVolume: Measured(metrics.MinCellVolume),
            MinCellDeterminantLayer: Measured(metrics.MinCellDeterminantLayer),
            MinCellDeterminantCore: Measured(metrics.MinCellDeterminantCore),
            LayerCoverage20PlusFraction: Measured(metrics.LayerCoverage20PlusFraction),
            LayerCoverage10PlusFraction: Measured(metrics.LayerCoverage10PlusFraction),
            // A region or a comparison with a value that is no number is left out; its failure names it.
            RegionCoverage: [.. (metrics.RegionCoverage ?? []).Where(r => double.IsFinite(r.FractionAtLeast20) && double.IsFinite(r.FractionAtLeast10))],
            YPlusP95: Measured(metrics.YPlusP95 ?? double.NaN),
            YPlusMax: Measured(metrics.YPlusMax ?? double.NaN),
            IsScreenOnly: isScreenOnly,
            Failures: failures,
            MinFaceWeight: Measured(metrics.MinFaceWeight),
            DeterminantSplitComputed: metrics.DeterminantSplitComputed,
            FailedCheckNames: metrics.FailedCheckNames,
            Geometry: metrics.Geometry is { } wing && new[] { wing.PatchAreaSquareMeters, wing.ExpectedAreaSquareMeters, wing.AreaDeviationFraction, wing.MaxAxisDeviationMeters }.All(double.IsFinite) ? wing : null,
            YPlusP95Basis: metrics.YPlusP95 is { } shown && double.IsFinite(shown) ? metrics.YPlusP95Basis : null,
            EvaluatorVersion: CurrentEvaluatorVersion);
    }

    /// <summary>The failed checks of checkMesh that refuse a mesh, by name; the gate only reports the others.</summary>
    internal static IReadOnlyList<string> RefusedChecks(MeshGateResult gate) => [.. (gate.FailedCheckNames ?? []).Where(n => !IsReportOnlyCheck(n))];

    private static bool IsReportOnlyCheck(string name) =>
        name.StartsWith("Cells with small determinant", StringComparison.Ordinal)
        || name.StartsWith("Concave cells", StringComparison.Ordinal);

    /// <summary>An unmeasured value (NaN) is recorded as null, never as a number (lens F4: NaN is not JSON).</summary>
    private static double? Measured(double value) => double.IsFinite(value) ? value : null;

    private static MeshGateFailure Fail(string measure, double observed, double threshold, string message) =>
        double.IsFinite(observed)
            ? new(measure, observed, threshold, message, MeshFailureState.Measured)
            : new(measure, -1.0, threshold, message.Contains("NaN", StringComparison.Ordinal) ? $"{measure} was not measured." : message, MeshFailureState.Missing);

    /// <summary>
    /// The same verdict with the place of each failure, where the mesh in memory has the value that the gate read. Its own skewness leaves out the
    /// boundary, so a value that is not the gate's within 1 % is another place and is not given.
    /// </summary>
    public static MeshGateResult WithPlaces(MeshGateResult gate, IReadOnlyList<MeshMeasurePlace>? places)
    {
        ArgumentNullException.ThrowIfNull(gate);
        return gate.Failures.Count == 0 ? gate : gate with { Failures = [.. gate.Failures.Select(Placed)] };

        MeshGateFailure Placed(MeshGateFailure f)
        {
            if (f.State != MeshFailureState.Measured) return f with { PlaceUnavailable = "not measured" };
            if (places?.FirstOrDefault(p => p.Measure == f.Measure) is not { } found) return f with { PlaceUnavailable = "no place is taken of this measure" };
            return Math.Abs(found.Value - f.Observed) <= 0.01 * Math.Abs(f.Observed) ? f with { Place = found.Place } : f with { PlaceUnavailable = "the mesh in memory has another largest value" };
        }
    }
}
