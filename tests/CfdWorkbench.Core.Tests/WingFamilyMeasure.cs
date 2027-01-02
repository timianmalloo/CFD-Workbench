using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using CfdWorkbench.Core;
using CfdWorkbench.Core.CfdRun;

namespace CfdWorkbench.Core.Tests;

/// <summary>
/// One wing meshed in memory at one first cell, and one table row of what the gate reads and of what no gate reads. No file, no WSL, no solve.
/// </summary>
internal static class WingFamilyMeasure
{
    /// <summary>
    /// The columns, in order. Lengths are in the unit of their name. "margin" is the smallest distance to a limit as a share of that limit
    /// (negative: over it), and "margin_of" names the measure; the layer growth counts only where it fails. A place is part, station and mm: aft of the tip's leading edge, past the
    /// tip's plane, up. "ratio_*" is the larger over the smaller distance from the two cell centres to the face between them.
    /// "surface_mm" is the largest distance between the drawn surface, its cap included, and the meshed wall, both ways (WingShapeDeviation, FR-200),
    /// with its region, span and chord fraction in "surface_at". "deviation" is the outline in plan only. The 0.3 mm gate is the larger of the
    /// surface, the plan and the cap, and a missing one of them is not faithful.
    /// </summary>
    internal static readonly string[] Columns =
    [
        "group", "wing", "cell_um", "revision", "result", "failed", "margin", "margin_of",
        "nonorth_deg", "nonorth_at", "skewness", "skewness_at", "aspect", "aspect_at", "weight", "weight_at", "bad_faces", "bad_volumes",
        "layers20_share", "layers_min", "area_dev_pct", "box_dev_mm",
        "growth_p95", "growth_max", "ratio_layers", "ratio_core_seam", "ratio_tip_plane", "ratio_span", "ratio_other", "ratio_max_at",
        "h_nose_um", "h_trailing_um", "h_surface_um", "h_tip_um", "h_cap_um", "h_max_um",
        "tilt_outer_deg", "tilt_corner_deg", "deviation_mm", "deviation_kind", "surface_mm", "surface_at", "cap_mm", "tip_chord_mm", "tip_slope", "cells", "seconds", "processor"
    ];

    /// <summary>
    /// The row of one wing. An exception that is no refusal of the mesher is the row "crash" with its name, so that one wing cannot take the rest
    /// of a run with it, and so that the comparison sees it: table.py counts it as worse, whatever stood there before.
    /// </summary>
    internal static string Row(WingFamily.Wing wing, double cellMicrometres, Func<byte[], double, StructuredWingMeshData>? build = null)
    {
        build ??= (source, cell) => StructuredWingMesh.Build(source, cell, new DomainExtents());
        var clock = Stopwatch.StartNew();
        var row = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["group"] = wing.Group, ["wing"] = wing.Name, ["cell_um"] = F(cellMicrometres, "0.00"), ["revision"] = StructuredWingMesh.Revision.ToString(CultureInfo.InvariantCulture),
            ["processor"] = RuntimeInformation.ProcessArchitecture.ToString()
        };
        try
        {
            byte[] source = wing.Source();
            row["tip_slope"] = F(WingFamily.TipSlope(source), "0.000");
            var tip = Placement.PlacedSections(source, [1.0], Placement.ChordGrid(201))[0];
            row["tip_chord_mm"] = F((tip.Upper[^1].X - tip.Upper[0].X) * 1000, "0.00");
            row["cap_mm"] = F(FoilSource.Parse(source).Definition is { Tip: "rounded" } d ? TipCapMath.MaxHalfThicknessMeters(tip) * d.TipCapRatio * 1000 : 0, "0.000");
            var surface = WingShapeRule.Worst(WingShapeDeviation.Measure(source, cellMicrometres * 1e-6)) ?? throw new InvalidOperationException("the surface measure gave no region");
            row["surface_mm"] = F(surface.MaxMeters * 1000, "0.000");
            row["surface_at"] = FormattableString.Invariant($"{surface.Region} {surface.Eta:0.0000} {surface.ChordFraction:0.000}");
            Measure(source, build(source, cellMicrometres * 1e-6), row);
        }
        catch (ContractError e) { row["result"] = "refused"; row["failed"] = e.Code; }
        // The boundary of one wing, as the harness's own Check: every other exception is a result of that wing.
        catch (Exception e) { row["result"] = "crash"; row["failed"] = e.GetType().Name; Console.Error.WriteLine($"{wing.Name} at {cellMicrometres} um: {e}"); }
        row["seconds"] = F(clock.Elapsed.TotalSeconds, "0.0");
        return string.Join('\t', Columns.Select(c => row.GetValueOrDefault(c, "-")));
    }

    private static string F(double value, string format) => value.ToString(format, CultureInfo.InvariantCulture);

    private static void Measure(byte[] source, StructuredWingMeshData mesh, Dictionary<string, string> row)
    {
        var q = StructuredMeshQuality.Measure(mesh, keepFields: true);
        var wing = mesh.Patches.Single(p => p.Name == "wing");
        var layers = Layers(mesh, wing.Start, wing.Count) ?? throw new InvalidOperationException("the layer probe did not measure the wing patch");
        var geometry = Shape(source, mesh, wing.Start, wing.Count);
        double root = StructuredWingMesh.RootChordMeters(source);

        var limits = new List<(string Name, double Margin)>
        {
            ("non-orthogonality", 1 - q.MaxNonOrthogonality / 70), ("skewness", 1 - q.MaxSkewness / 4), ("aspect", 1 - q.MaxAspectRatio / StructuredMeshQuality.MaxAspectRatioLimit),
            ("weight", q.MinWeight / MeshGateEvaluator.MinFaceWeightLimit - 1), ("growth", 1 - layers.ExpansionRatioP95 / MeshGateEvaluator.MaxLayerExpansionRatioLimit),
            ("area", 1 - Math.Abs(geometry.AreaDeviationFraction) / MeshGateEvaluator.MaxWingAreaDeviationFraction),
            ("box", 1 - geometry.MaxAxisDeviationMeters / MeshGateEvaluator.MaxWingBoxAxisDeviationMeters)
        };
        // The layer growth is 1.19 of 1.2 by design on every wing: as long as it holds, it would hide the margin that moves.
        var worst = limits.Where(l => l.Name != "growth" || !(l.Margin >= 0)).MinBy(l => l.Margin);
        int checkMesh = new[] { q.NonPositiveVolumes > 0, q.FaceTetFailures > 0, !(q.MaxAspectRatio <= StructuredMeshQuality.MaxAspectRatioLimit), !(q.MaxNonOrthogonality <= 70), !(q.MaxSkewness <= 4) }.Count(b => b);
        // The product's own gate gives the verdict, on the metrics that its harvest would hand it.
        var gate = MeshGateEvaluator.EvaluateMeshGate(new MeshMetrics(
            MinCellVolume: q.MinCellVolume, InvalidFaces: q.FaceTetFailures, ZeroAreaFaces: 0, OpenCells: 0, FailedCheckMeshCount: checkMesh,
            MaxNonOrthogonalityDeg: q.MaxNonOrthogonality, MaxInternalSkewness: q.MaxSkewness, MaxBoundarySkewness: q.MaxSkewness,
            MinCellDeterminantLayer: double.NaN, MinCellDeterminantCore: double.NaN, MinStructuredDeterminant: null, MeanStructuredDeterminant: null,
            UpstreamChords: (Extent(mesh, wing.Start, wing.Count).Min - mesh.X.Min()) / root, DownstreamChords: (mesh.X.Aggregate(Math.Max) - Extent(mesh, wing.Start, wing.Count).Max) / root,
            LayerExpansionRatio: layers.ExpansionRatioP95, LayerCoverage20PlusFraction: layers.AtLeast20Fraction, LayerCoverage10PlusFraction: layers.AtLeast10Fraction,
            RegionCoverage: layers.Regions, YPlusMin: null, YPlusP95: null, YPlusMax: null, WallFunctionLayerPoints: null, MinFaceWeight: q.MinWeight,
            FailedCheckNames: checkMesh == 0 ? [] : ["checkMesh"], DeterminantSplitComputed: false, Geometry: geometry),
            new MeshGateOptions(WallTreatmentKind.WallResolved, FieldIsStationary: false));
        var failed = limits.Where(l => !(l.Margin >= 0)).Select(l => l.Name).ToList();
        if (q.NonPositiveVolumes > 0) failed.Add("volumes");
        if (q.FaceTetFailures > 0) failed.Add("faces");
        // A limit that has no margin of its own (layer coverage, the domain) keeps the gate's name for it.
        failed.AddRange(gate.Failures.Select(f => f.Measure).Where(m => m is not ("FailedCheckMeshCount" or "MaxNonOrthogonalityDeg" or "MaxInternalSkewness" or "MaxBoundarySkewness"
            or "MinFaceWeight" or "LayerExpansionRatio" or "WingAreaDeviationFraction" or "WingBoxAxisDeviationMeters" or "MinCellVolume" or "InvalidFaces")));
        if (gate.Passed != (failed.Count == 0)) throw new InvalidOperationException($"the gate says {gate.Passed}, the row names [{string.Join(", ", failed)}]");

        string At(double[] centres, int at, int cell) => Place(mesh, q, centres[3 * at], centres[3 * at + 1], centres[3 * at + 2], cell);
        string AtFace(int face) => At(q.FaceCentres, face, mesh.Owner[face]);
        row["result"] = gate.Passed ? "pass" : "fail";
        row["failed"] = failed.Count == 0 ? "-" : string.Join(',', failed);
        row["margin"] = F(worst.Margin, "0.0000");
        row["margin_of"] = worst.Name;
        row["nonorth_deg"] = F(q.MaxNonOrthogonality, "0.00");
        row["nonorth_at"] = AtFace(q.Faces.NonOrthogonality);
        row["skewness"] = F(q.MaxSkewness, "0.000");
        row["skewness_at"] = AtFace(q.Faces.Skewness);
        row["aspect"] = F(q.MaxAspectRatio, "0.0");
        row["aspect_at"] = At(q.CellCentres, q.AspectCell, q.AspectCell);
        row["weight"] = F(q.MinWeight, "0.0000");
        row["weight_at"] = AtFace(q.Faces.Weight);
        row["bad_faces"] = F(q.FaceTetFailures, "0");
        row["bad_volumes"] = F(q.NonPositiveVolumes, "0");
        row["layers20_share"] = F(layers.AtLeast20Fraction, "0.0000");
        row["layers_min"] = F(layers.MinLayers, "0");
        row["area_dev_pct"] = F(geometry.AreaDeviationFraction * 100, "0.000");
        row["box_dev_mm"] = F(geometry.MaxAxisDeviationMeters * 1000, "0.000");
        row["growth_p95"] = F(layers.ExpansionRatioP95, "0.0000");
        row["growth_max"] = F(layers.ExpansionRatioMax, "0.0000");
        SizeRatios(mesh, q, row, AtFace);
        FirstCells(mesh, q, wing.Start, wing.Count, row);
        row["tilt_outer_deg"] = F(q.OuterTipTilt, "0.0");
        row["tilt_corner_deg"] = F(q.CornerTilt, "0.0");
        row["deviation_mm"] = F(PlanDeviation(source, mesh, wing.Start, wing.Count) * 1000, "0.000");
        row["deviation_kind"] = "plan";
        row["cells"] = F(mesh.Cells, "0");
    }

    private static string Place(StructuredWingMeshData mesh, StructuredMeshQuality q, double x, double y, double z, int cell)
    {
        double past = y - q.Tip.Y;
        string part = mesh.CellColumn[cell] >= mesh.CoreColumnStart ? "core" : "outer", station = past > 0 ? "past-tip" : "wing";
        return FormattableString.Invariant($"{part}/{station} {(x - q.Tip.LeX) * 1000:0.0} {past * 1000:0.00} {(z - q.Tip.LeZ) * 1000:0.0}");
    }

    private static WallLayerReport? Layers(StructuredWingMeshData mesh, int start, int count)
    {
        var points = new (double X, double Y, double Z)[mesh.Points];
        for (int i = 0; i < mesh.Points; i++) points[i] = (mesh.X[i], mesh.Y[i], mesh.Z[i]);
        var faces = new int[mesh.Faces][];
        for (int f = 0; f < mesh.Faces; f++) faces[f] = mesh.FaceNodes[mesh.FaceStart[f]..mesh.FaceStart[f + 1]];
        return PolyMeshProbe.MeasureWallLayers(points, faces, mesh.Owner, mesh.Neighbour, start, count);
    }

    private static (double Min, double Max) Extent(StructuredWingMeshData mesh, int start, int count)
    {
        var nodes = mesh.FaceNodes.AsSpan(mesh.FaceStart[start], mesh.FaceStart[start + count] - mesh.FaceStart[start]);
        double min = double.MaxValue, max = double.MinValue;
        foreach (int p in nodes) { min = Math.Min(min, mesh.X[p]); max = Math.Max(max, mesh.X[p]); }
        return (min, max);
    }

    /// <summary>The area vector of a face, by the fan about the mean of its nodes.</summary>
    private static (double X, double Y, double Z) Area(StructuredWingMeshData mesh, int face)
    {
        int s = mesh.FaceStart[face], n = mesh.FaceStart[face + 1] - s, first = mesh.FaceNodes[s];
        double x = 0, y = 0, z = 0;
        for (int i = 1; i + 1 < n; i++)
        {
            int p = mesh.FaceNodes[s + i], r = mesh.FaceNodes[s + i + 1];
            double ax = mesh.X[p] - mesh.X[first], ay = mesh.Y[p] - mesh.Y[first], az = mesh.Z[p] - mesh.Z[first];
            double bx = mesh.X[r] - mesh.X[first], by = mesh.Y[r] - mesh.Y[first], bz = mesh.Z[r] - mesh.Z[first];
            x += 0.5 * (ay * bz - az * by); y += 0.5 * (az * bx - ax * bz); z += 0.5 * (ax * by - ay * bx);
        }
        return (x, y, z);
    }

    /// <summary>The meshed wing against the staged surface, as the gate's R5 reads it: the area, and the sides of the box.</summary>
    private static WingGeometryDeviation Shape(byte[] source, StructuredWingMeshData mesh, int start, int count)
    {
        var stl = CfMeshSurface.Geometry(StlExport.Build(StructuredWingMesh.FlatTipLoftSource(source), "foil", 1, StlScope.Half, StlExport.PrintMm).Bytes);
        double area = 0;
        double[] low = [double.MaxValue, double.MaxValue, double.MaxValue], high = [double.MinValue, double.MinValue, double.MinValue];
        for (int f = start; f < start + count; f++)
        {
            var a = Area(mesh, f);
            area += Math.Sqrt(a.X * a.X + a.Y * a.Y + a.Z * a.Z);
            for (int i = mesh.FaceStart[f]; i < mesh.FaceStart[f + 1]; i++)
            {
                int p = mesh.FaceNodes[i];
                foreach (var (axis, v) in new[] { (0, mesh.X[p]), (1, mesh.Y[p]), (2, mesh.Z[p]) }) { low[axis] = Math.Min(low[axis], v); high[axis] = Math.Max(high[axis], v); }
            }
        }
        double box = new[] { low[0] - stl.MinX, low[1] - stl.MinY, low[2] - stl.MinZ, high[0] - stl.MaxX, high[1] - stl.MaxY, high[2] - stl.MaxZ }.Select(Math.Abs).Aggregate(Math.Max);
        return new WingGeometryDeviation(area, stl.HalfWettedAreaSquareMeters, area / stl.HalfWettedAreaSquareMeters - 1, box);
    }

    /// <summary>
    /// The largest size jump across a face, by the seam it lies on: between layers of one column, between the outer grid and the core,
    /// across the tip's plane, between stations elsewhere, and all others (along the wall, the wake, inside the core).
    /// </summary>
    private static void SizeRatios(StructuredWingMeshData mesh, StructuredMeshQuality q, Dictionary<string, string> row, Func<int, string> at)
    {
        string[] seams = ["ratio_layers", "ratio_core_seam", "ratio_tip_plane", "ratio_span", "ratio_other"];
        var largest = new double[seams.Length];
        var face = new int[seams.Length];
        for (int f = 0; f < mesh.Neighbour.Length; f++)
        {
            int o = mesh.Owner[f], n = mesh.Neighbour[f];
            var a = Area(mesh, f);
            double To(int cell) => Math.Abs(a.X * (q.FaceCentres[3 * f] - q.CellCentres[3 * cell]) + a.Y * (q.FaceCentres[3 * f + 1] - q.CellCentres[3 * cell + 1])
                + a.Z * (q.FaceCentres[3 * f + 2] - q.CellCentres[3 * cell + 2]));
            double near = To(o), far = To(n), ratio = Math.Max(near, far) / Math.Max(Math.Min(near, far), 1e-300);
            int co = mesh.CellColumn[o], cn = mesh.CellColumn[n];
            double y = mesh.Y[mesh.FaceNodes[mesh.FaceStart[f]]];
            bool station = true;
            for (int i = mesh.FaceStart[f] + 1; i < mesh.FaceStart[f + 1]; i++) station &= mesh.Y[mesh.FaceNodes[i]] == y;
            int seam = station ? y == q.Tip.Y ? 2 : 3
                : co >= mesh.CoreColumnStart != cn >= mesh.CoreColumnStart ? 1
                : co < mesh.CoreColumnStart && co / mesh.RadialCells == cn / mesh.RadialCells ? 0 : 4;
            if (ratio > largest[seam]) { largest[seam] = ratio; face[seam] = f; }
        }
        for (int i = 0; i < seams.Length; i++) row[seams[i]] = F(largest[i], "0.00");
        row["ratio_max_at"] = at(face[Array.IndexOf(largest, largest.Max())]);
    }

    /// <summary>
    /// The median first-cell height by region: the first and last 5 % of the chord, the rest, the last 2 mm of span, and the tip's face.
    /// The largest one on the wall stands beside them.
    /// </summary>
    private static void FirstCells(StructuredWingMeshData mesh, StructuredMeshQuality q, int start, int count, Dictionary<string, string> row)
    {
        var rails = new Dictionary<double, (double Le, double Te)>();
        for (int i = mesh.FaceStart[start]; i < mesh.FaceStart[start + count]; i++)
        {
            int p = mesh.FaceNodes[i];
            var held = rails.GetValueOrDefault(mesh.Y[p], (double.MaxValue, double.MinValue));
            rails[mesh.Y[p]] = (Math.Min(held.Item1, mesh.X[p]), Math.Max(held.Item2, mesh.X[p]));
        }
        string[] regions = ["h_nose_um", "h_trailing_um", "h_surface_um", "h_tip_um", "h_cap_um"];
        var heights = regions.Select(_ => new List<double>()).ToArray();
        for (int f = start; f < start + count; f++)
        {
            var a = Area(mesh, f);
            double height = q.TripleVolumes[mesh.Owner[f]] / 3 / Math.Sqrt(a.X * a.X + a.Y * a.Y + a.Z * a.Z);
            double inner = double.MaxValue, y = q.FaceCentres[3 * f + 1];
            for (int i = mesh.FaceStart[f]; i < mesh.FaceStart[f + 1]; i++) inner = Math.Min(inner, mesh.Y[mesh.FaceNodes[i]]);
            var (le, te) = rails[inner];
            double u = (q.FaceCentres[3 * f] - le) / (te - le);
            heights[inner == q.Tip.Y ? 4 : q.Tip.Y - y < 0.002 ? 3 : u < 0.05 ? 0 : u > 0.95 ? 1 : 2].Add(height * 1e6);
        }
        for (int i = 0; i < regions.Length; i++)
        {
            heights[i].Sort();
            row[regions[i]] = heights[i].Count == 0 ? "-" : F(heights[i][heights[i].Count / 2], "0.000");
        }
        row["h_max_um"] = F(heights.Where(h => h.Count > 0).Max(h => h[^1]), "0.000");
    }

    /// <summary>
    /// How far the outline of the meshed wing is from the drawn one in plan, both ways, over the last 15 % of the half span; inboard of that
    /// the mesher takes the drawn sections as they are. The surface distance is surface_mm, measured apart from this outline.
    /// </summary>
    private static double PlanDeviation(byte[] source, StructuredWingMeshData mesh, int start, int count)
    {
        double half = Placement.TipOf(source).HalfSpanMeters, from = 0.85 * half;
        double[] etas = [.. Enumerable.Range(0, 200).Select(i => 0.8 + i / 2000.0), .. Enumerable.Range(0, 2001).Select(i => 1 - 0.1 * Math.Pow(1 - i / 2000.0, 3))];
        var drawn = Placement.PlacedSections(source, etas, [0.0, 1.0]).Select((s, i) => (Y: etas[i] * half, Le: s.Upper[0].X, Te: s.Upper[^1].X)).ToArray();
        var rails = new SortedDictionary<double, (double Le, double Te)>();
        for (int i = mesh.FaceStart[start]; i < mesh.FaceStart[start + count]; i++)
        {
            int p = mesh.FaceNodes[i];
            if (mesh.Y[p] < 0.8 * half) continue;
            var held = rails.GetValueOrDefault(mesh.Y[p], (double.MaxValue, double.MinValue));
            rails[mesh.Y[p]] = (Math.Min(held.Item1, mesh.X[p]), Math.Max(held.Item2, mesh.X[p]));
        }
        // The outline as one line: out along the leading edge, across the tip, back along the trailing edge.
        static (double X, double Y)[] Line((double Y, double Le, double Te)[] rail) => [.. rail.Select(r => (r.Le, r.Y)), .. rail.Reverse().Select(r => (r.Te, r.Y))];
        var (a, b) = (Line(drawn), Line([.. rails.Select(r => (r.Key, r.Value.Le, r.Value.Te))]));
        return Math.Sqrt(Math.Max(Farthest(a, b), Farthest(b, a)));

        double Farthest((double X, double Y)[] line, (double X, double Y)[] other)
        {
            double farthest = 0;
            for (int i = 1; i < line.Length; i++)
            {
                if (Math.Max(line[i].Y, line[i - 1].Y) < from) continue;
                double dx = line[i].X - line[i - 1].X, dy = line[i].Y - line[i - 1].Y;
                // Points between the nodes count too, so that a long edge cannot hide its middle.
                int steps = 1 + (int)(Math.Sqrt(dx * dx + dy * dy) / 1e-4);
                for (int k = 0; k <= steps; k++) farthest = Math.Max(farthest, Nearest(line[i - 1].X + dx * k / steps, line[i - 1].Y + dy * k / steps, other));
            }
            return farthest;
        }

        static double Nearest(double x, double y, (double X, double Y)[] line)
        {
            double best = double.MaxValue;
            for (int i = 1; i < line.Length; i++)
            {
                double ex = line[i].X - line[i - 1].X, ey = line[i].Y - line[i - 1].Y, l = ex * ex + ey * ey;
                double t = l > 0 ? Math.Clamp(((x - line[i - 1].X) * ex + (y - line[i - 1].Y) * ey) / l, 0, 1) : 0;
                double mx = x - line[i - 1].X - t * ex, my = y - line[i - 1].Y - t * ey;
                best = Math.Min(best, mx * mx + my * my);
            }
            return best;
        }
    }
}
