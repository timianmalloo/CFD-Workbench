using CfdWorkbench.Analysis.Optimization;
using CfdWorkbench.Analysis.Results;
using CfdWorkbench.Analysis.Studio;
using CfdWorkbench.Core;
using CfdWorkbench.Core.Results;
using static CfdWorkbench.Analysis.Tests.AnalysisChecks;

namespace CfdWorkbench.Analysis.Tests;

/// <summary>TV r1: a value that nobody computed, measured or stated is not shown as a result.</summary>
internal static class TruthfulValuesTests
{
    internal static void Run()
    {
        Check("TruthfulValues_LocalRun_ShowsItsStripLiftAndNoSurfacePressure", LocalRunHasNoSurfacePressure);
        Check("TruthfulValues_LocalPreview_ClaimsNoWallShearAndNoSeparation", LocalPreviewClaimsNoWallShear);
        Check("TruthfulValues_LocalPreview_NotTrimmedToTheLoad_SaysSo", LocalPreviewSaysItIsNotTrimmed);
        Check("TruthfulValues_LocalPreview_UsesTheStatedDepth_OrHasNoCriticalSpeed", PreviewUsesTheStatedDepth);
        Check("TruthfulValues_LocalPreview_AStripsDragKeepsItsSign", StripDragKeepsItsSign);
        Check("TruthfulValues_LocalPreview_AStripWithoutNcrit4_HasNoDrag", PreviewDragIsNcrit4Alone);
        Check("TruthfulValues_OneNcritAlone_IsNoTotalDragInTheChart", OneNcritIsNoTotalDrag);
        Check("TruthfulValues_OneNcritAlone_RefusesTheOptimizerPoint", OneNcritRefusesThePoint);
    }

    private static void LocalRunHasNoSurfacePressure()
    {
        using AuthoringSession session = FlaggedDragTests.Opened();
        AnalysisRun run = Evaluate(session, new ProductWingMethod(Settings.Default with { NSpanPerHalf = 8, NChord = 2 }));
        UnifiedResultSample sample = ResultsService.ProjectWorkspace(session).Samples.Single();
        SurfaceFieldProjection shown = ResultsService.ProjectSurfaceField(session, sample, "Cp");
        string rows = string.Join("; ", shown.TableTwin.Rows.Take(3).Select(r => $"{r.Location} · {r.Variable} = {r.DisplayValue} ({r.StatusFlag})"));
        Equal(0, shown.Nodes.Count(n => n.Value is not null), $"points of the wing with a \"pressure\" (first strip Cl {run.Strips[0].ClLocal:0.000}; the table reads {rows})");
        Equal(true, sample.SurfaceCpData is null && shown is { MinValue: null, MaxValue: null }, "no Cp data and no Cp range");
        FieldLayerDescriptor layer = sample.Manifest.ResolveLayer(FieldLayerKind.SurfaceCp);
        Equal("False, Not assessed: a local run stores lift, not surface pressure", $"{layer.Available}, {layer.UnavailableReason}", "the Cp layer");
        Equal(run.Strips.Count, shown.TableTwin.Rows.Count, "the table holds one row for each strip");
        Equal(true, shown.TableTwin.Rows.All(r => r.Variable == "Cl·c/c̄"), "under the name of what it is: " + rows);
        Equal(false, ResultsService.ComputeDifferenceFlood(sample, sample, "Cp").Available, "and two local runs have no pressure difference");
    }

    private static void LocalPreviewClaimsNoWallShear()
    {
        byte[] foil = FoilSource.NewDefault();
        foreach (double alpha in new[] { 3.5, 8.5 })
        {
            var preview = LocalFlowBundleSynthesizer.Synthesize(foil, "r1", "surface", 18.0, alpha);
            var shear = preview.SurfaceSamples.Where(s => double.IsFinite(s.CfX) || double.IsFinite(s.TauW)).ToArray();
            Equal(0, shear.Length, $"points of the preview at {alpha}° with a wall shear that nothing computed (the first is {shear.FirstOrDefault()?.CfX:0.0000})");
            Equal("", string.Join("; ", preview.HotspotPins.Where(p => p.Unit == "Cf,x").Select(p => $"{p.Title}, {p.Detail}")), "pins that name a wall shear");
            Equal(true, preview.SectionSlices.All(s => s is { MinCfX: null, HasShearReversal: false }) && !preview.HasShearReversal, "no slice has one");
            Equal(true, preview.SurfaceSamples.All(s => double.IsFinite(s.Cp)), "the panel pressure stays");
        }
    }

    private static void LocalPreviewSaysItIsNotTrimmed()
    {
        byte[] foil = FoilSource.NewDefault();
        var heavy = LocalFlowBundleSynthesizer.Synthesize(foil, "r1", "surface", 8.0, 3.5, targetLoadNewtons: 5000.0);
        Equal(true, heavy.FlowFieldNote is { } note && note.StartsWith("Not trimmed to the load: ", StringComparison.Ordinal) && note.EndsWith(" the load is 5000 N", StringComparison.Ordinal),
            "a load that the wing does not carry at 8 kn is named: " + (heavy.FlowFieldNote ?? "nothing said"));
        var carried = LocalFlowBundleSynthesizer.Synthesize(foil, "r1", "surface", 18.0, 3.5, targetLoadNewtons: 900.0);
        Equal(null, carried.FlowFieldNote, "a load that it carries needs no word");
    }

    /// <summary>A stated depth is used as it is, however shallow or deep, and a missing one is not replaced.</summary>
    private static void PreviewUsesTheStatedDepth()
    {
        byte[] foil = FoilSource.NewDefault();
        var water = WaterTable.At(18.0, 35.0);
        var wrong = new List<string>();
        foreach (double depth in new[] { 0.02, 0.03, 0.45, 8.0 })
        {
            var at = LocalFlowBundleSynthesizer.Synthesize(foil, "r1", "surface", 18.0, 3.5, depthRefMeters: depth, water: water);
            double expected = Math.Sqrt(2 * (101_325.0 + water.Rho * OperatingPoints.Gravity * depth - water.Pv) / (water.Rho * -at.MinCp!.Value)) / 0.5144444444444445;
            if (at.Provenance.DepthRefMeters != depth || !(Math.Abs(at.MinVCritKnots!.Value - expected) <= 1e-6))
                wrong.Add(FormattableString.Invariant($"a stated depth of {depth} m became {at.Provenance.DepthRefMeters} m, {at.MinVCritKnots:0.000} kn for {expected:0.000} kn"));
        }
        Equal("", string.Join("; ", wrong), "stated depths that were replaced");

        var unset = LocalFlowBundleSynthesizer.Synthesize(foil, "r1", "surface", 18.0, 3.5, depthRefMeters: null, water: water);
        Equal(true, unset is { Provenance.DepthRefMeters: null, MinVCritKnots: null, CavitationPockets.Count: 0 } && unset.SurfaceSamples.All(s => s.VCritKnots is null) && unset.SectionSlices.All(s => s.MinVCritKnots is null)
            && unset.HotspotPins.All(p => !p.Detail.Contains("V_crit", StringComparison.Ordinal)), $"without a depth there is no critical speed: {unset.MinVCritKnots}, {unset.CavitationPockets!.Count} pockets");
        Equal(true, unset.MinCp is < 0, "the pressure stays");
        Equal("critical speed not assessed: no depth is set", LocalFlowBundleSynthesizer.CriticalSpeedNotAssessed(unset.Provenance.DepthRefMeters), "the words without a depth");
        var above = LocalFlowBundleSynthesizer.Synthesize(foil, "r1", "surface", 18.0, 3.5, depthRefMeters: -0.1, water: water);
        Equal(", 0, critical speed not assessed: depth -0.10 m is outside the range, above 0 m", FormattableString.Invariant($"{above.MinVCritKnots}, {above.CavitationPockets!.Count}, {LocalFlowBundleSynthesizer.CriticalSpeedNotAssessed(above.Provenance.DepthRefMeters)}"), "a depth that the screen cannot take is named");
        Equal(null, LocalFlowBundleSynthesizer.CriticalSpeedNotAssessed(0.02), "0.02 m needs no word");
    }

    /// <summary>A strip in upwash has a negative induced drag. An arrow held at 0 hides it, and the arrows then add up to more than the wing's drag.</summary>
    private static void StripDragKeepsItsSign()
    {
        var water = WaterTable.At(18.0, 35.0);
        var method = new ProductWingMethod(Settings.WithStations(Settings.Default with { NSpanPerHalf = 16, NChord = 2 }));
        int negative = 0;
        var hidden = new List<string>();
        foreach ((string name, double washout) in new[] { ("as it is", 0.0), ("6° washout", -6.0) })
            foreach (double alpha in new[] { 0.0, 2.5, 5.0 })
            {
                byte[] foil = Twisted(washout);
                var op = new OperatingPoint(14 * 0.5144444444444445, 101_325.0, 0.45, "root-le", alpha, null);
                var sections = Placement.Sections(foil, method.Settings.SectionEtas!, method.Settings.SectionXs!, CancellationToken.None);
                var strips = method.Couple(foil, sections, method.Solve(sections, op, water, CancellationToken.None), op, water, CancellationToken.None);
                double rad = VortexLattice.ToRadians(alpha), q = 0.5 * water.Rho * op.Speed * op.Speed;
                double[] near = [.. strips.Select(s => s.Fx * Math.Cos(rad) + s.Fz * Math.Sin(rad))];
                double? far = Loads.InducedDrag(strips, water.Rho, s => Math.Abs(s.YHigh!.Value - s.YLow!.Value)).Value;
                Console.WriteLine(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"INFO strip drag, {name}, {alpha}°: signed {near.Sum():0.000} N, held at 0 {near.Sum(d => Math.Max(0, d)):0.000} N, Trefftz {far:0.000} N, {near.Count(d => d < 0)} of {near.Length} strips below 0, least {near.Min():0.0000} N"));
                var arrows = LocalFlowBundleSynthesizer.Synthesize(foil, "r1", "surface", 14.0, alpha, water: water).SpanForceVectors!;
                foreach (var arrow in arrows.Where(a => double.IsFinite(a.DragPerMeterN)))
                {
                    int i = Enumerable.Range(0, strips.Count).MinBy(k => Math.Abs(strips[k].Eta - arrow.Eta));
                    if (near[i] < 0) negative++;
                    double width = Math.Abs(strips[i].YHigh!.Value - strips[i].YLow!.Value);
                    double expected = near[i] / width + q * strips[i].Chord * strips[i].CdNcrit4.Value!.Value;
                    if (!(Math.Abs(expected - arrow.DragPerMeterN) <= 1e-6 * Math.Max(1, Math.Abs(expected))))
                        hidden.Add(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{name}, {alpha}°, span {arrow.Eta:0.00}: {arrow.DragPerMeterN:0.00} N/m for {expected:0.00}"));
                }
            }
        Equal(true, negative > 0, "fixture: a strip has a negative induced drag");
        Equal(0, hidden.Count, "arrows whose drag is not the strip's: " + string.Join("; ", hidden.Take(4)));
    }

    /// <summary>The preview names Ncrit 4 beside its drag, so a strip that has a drag at Ncrit 2 alone gives no arrow of drag and no total (the reader of record's check).</summary>
    private static void PreviewDragIsNcrit4Alone()
    {
        byte[] foil = FoilSource.NewDefault();
        var water = WaterTable.At(18.0, 35.0);
        var method = new ProductWingMethod(Settings.WithStations(Settings.Default with { NSpanPerHalf = 16, NChord = 2 }));
        var op = new OperatingPoint(14 * 0.5144444444444445, 101_325.0, 0.45, "root-le", 3.5, null);
        var sections = Placement.Sections(foil, method.Settings.SectionEtas!, method.Settings.SectionXs!, CancellationToken.None);
        var strips = method.Couple(foil, sections, method.Solve(sections, op, water, CancellationToken.None), op, water, CancellationToken.None);
        int at = Enumerable.Range(0, strips.Count).First(i => strips[i].Eta is > 0.3 and < 0.7);
        Equal(true, strips.All(s => s.CdNcrit2.Value is > 0 && s.CdNcrit4.Value is > 0), "fixture: every strip has both drags");
        StripLoad[] changed = [.. strips.Select((s, i) => i == at ? s with { CdNcrit4 = new StripValue(null, "ANA-POLAR-LOW-CONFIDENCE") } : s)];
        double q = 0.5 * water.Rho * op.Speed * op.Speed, span = method.Reference(foil).BRef;

        double[] etas = [0.0, 0.25, 0.5, 0.75, 0.95];
        var arrows = LocalFlowBundleSynthesizer.BuildSpanForceVectorsFromStrips(changed, Placement.PlacedSections(foil, etas, Placement.ChordGrid(29), CancellationToken.None), etas, q, VortexLattice.ToRadians(3.5));
        var arrow = arrows.Single(a => a.Eta == strips[at].Eta);
        Equal(true, double.IsNaN(arrow.DragPerMeterN) && double.IsNaN(arrow.LocalCd), FormattableString.Invariant($"a drag arrow of {arrow.DragPerMeterN:0.000} N/m: the drag at Ncrit 2 under the name of Ncrit 4"));
        Equal(arrows.Count - 1, arrows.Count(a => double.IsFinite(a.DragPerMeterN)), "the other strips keep their arrows");
        double? total = LocalFlowBundleSynthesizer.WingDragNewtons(changed, 1.0, q, span);
        Equal(null, total, "a total with one strip at Ncrit 2");

        // No wing of the fixtures has an induced sum below 0; the total takes its sign as it is.
        double profile = LocalFlowBundleSynthesizer.WingDragNewtons(strips, 0.0, q, span)!.Value;
        double below = LocalFlowBundleSynthesizer.WingDragNewtons(strips, -0.5, q, span)!.Value;
        Equal(true, profile > 0 && Math.Abs(profile - 0.5 - below) < 1e-9, FormattableString.Invariant($"an induced sum of -0.5 N on {profile:0.000} N of section drag gives {below:0.000} N"));
    }

    private static byte[] Twisted(double tipDegrees)
    {
        using AuthoringSession session = OptimizationEngineTests.OpenedExample();
        if (tipDegrees == 0) return session.Snapshot().Source;
        var tip = Channels.View(session.Snapshot().Source, "twist", "Accepted", 0).Points[^1];
        var draft = session.BeginPointGesture(Guid.NewGuid().ToString("D"), "twist", tip.Id);
        var frame = session.UpdatePointGesture(draft.Id, draft.Generation, tip.SpanMeters, tip.Ordinate + tipDegrees);
        session.Apply(Guid.NewGuid().ToString("D"), session.Validate(frame.Draft.Id, frame.Draft.Generation));
        return session.Snapshot().Source;
    }

    private static void OneNcritIsNoTotalDrag()
    {
        using AuthoringSession session = FlaggedDragTests.Opened();
        AnalysisRun run = Evaluate(session, new OneNcritWing(new ProductWingMethod(Settings.Default with { NSpanPerHalf = 8, NChord = 2 })));
        Equal(true, Loads.WingDrag(run, 2).Value is null && Loads.WingDrag(run, 4).Value is > 0, "fixture: Ncrit 4 alone has a drag");
        SweepChartData chart = ResultsPerformanceChartBuilder.BuildForSession(session, ResultsPerformanceChartBuilder.TierLocal, UnitPreferences.ScientificLegacy(Units.Metric));
        SweepCurveSeries drag = chart.Series[1];
        Equal(0, drag.PrimarySegments.Sum(s => s.Points.Count), $"points of \"{drag.Label}\" made from Ncrit 4 alone");
        Equal("Not assessed: a part of the wing has no section drag, because polar confidence is below the floor", drag.Gaps.Single().Reason, "the gap says why");
        Equal(1, chart.Series[0].PrimarySegments.Sum(s => s.Points.Count), "the lift stays");
    }

    private static void OneNcritRefusesThePoint()
    {
        using AuthoringSession session = OptimizationEngineTests.OpenedExample();
        var method = new ProductWingMethod(Settings.WithStations(Settings.Default with { NSpanPerHalf = 10, NChord = 2 }));
        OptimizationPreview preview = OptimizationEngineTests.ExamplePreview(session, method);
        OptimizationDefinition definition = preview.Definition!;
        double[] start = [.. definition.Variables.Select(v => v.BaselineValue)];
        byte[] source = session.Snapshot().Source;
        var (whole, _) = new OptimizationEngine(method).EvaluateVector(0, source, definition, start, null, null, null);
        Equal(true, whole.PointMetrics.All(p => p.Feasible), "fixture: every point has a drag at both Ncrit");
        var (half, _) = new OptimizationEngine(new OneNcritWing(method)).EvaluateVector(0, source, definition, start, null, null, null);
        foreach (var point in half.PointMetrics)
            Equal("False, OPT-SECTION-DRAG-MISSING, no drag", $"{point.Feasible}, {point.RefusalCode ?? "no refusal"}, {(point.DragN is { } n ? $"ranked on {n:0.00} N at Ncrit 4 alone" : "no drag")}", point.PointId);
        Equal(true, !half.Feasible && half.ObjectiveScalar is null, "and the design is not ranked");

        // A project of an older version holds such a design as a result: its study says that the order is not reliable.
        var record = new OptimizationService(session, method).Queue(preview, "older version");
        var old = whole with { PointMetrics = [whole.PointMetrics[0] with { CdNcrit2 = null }, .. whole.PointMetrics.Skip(1)] };
        const string warning = "Not comparable: in 1 of these designs the drag at one point is known at one Ncrit only";
        Equal(true, OptimizationProjection.BuildPareto(record with { Evaluations = [old] }).BasisNote.StartsWith(warning, StringComparison.Ordinal), "an older record says so");
        Equal(false, OptimizationProjection.BuildPareto(record with { Evaluations = [whole] }).BasisNote.Contains("Not comparable", StringComparison.Ordinal), "a record with both does not");
    }

    private static AnalysisRun Evaluate(AuthoringSession session, IWingMethod method) =>
        new AnalysisService(session, method).EvaluateAsync(OperatingPoints.Custom(7.0, 2.0, 0.5), WaterTable.At(22, OperatingPoints.SaltSalinityGPerKg),
            Tier.VlmStrip, new Scope.Wing(), CancellationToken.None).GetAwaiter().GetResult();

    /// <summary>The product method with the Ncrit 2 polar below the confidence floor on one strip.</summary>
    private sealed class OneNcritWing(IWingMethod inner) : IWingMethod
    {
        public RunMethod Method => inner.Method;
        public RunSettings Settings => inner.Settings;
        public double ReconciliationTolerance => inner.ReconciliationTolerance;
        public RunReference Reference(byte[] source) => inner.Reference(source);
        public LatticeSolution Solve(IReadOnlyList<SectionSample> sections, OperatingPoint op, WaterRecord water, CancellationToken cancellation) =>
            inner.Solve(sections, op, water, cancellation);
        public IReadOnlyList<StripLoad> Couple(IReadOnlyList<SectionSample> sections, LatticeSolution solution, OperatingPoint op, WaterRecord water, CancellationToken cancellation) =>
            Without(inner.Couple(sections, solution, op, water, cancellation));
        public IReadOnlyList<StripLoad> Couple(byte[] source, IReadOnlyList<SectionSample> sections, LatticeSolution solution, OperatingPoint op, WaterRecord water, CancellationToken cancellation) =>
            Without(inner.Couple(source, sections, solution, op, water, cancellation));
        private static StripLoad[] Without(IReadOnlyList<StripLoad> strips) =>
            [.. strips.Select((s, i) => i == strips.Count / 2 ? s with { CdNcrit2 = new StripValue(null, "ANA-POLAR-LOW-CONFIDENCE") } : s)];
    }
}
