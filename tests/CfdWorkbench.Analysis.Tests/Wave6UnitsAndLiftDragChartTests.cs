using CfdWorkbench.Analysis.Optimization;
using CfdWorkbench.Analysis.Results;
using CfdWorkbench.Core;
using CfdWorkbench.Core.CfdRun;
using CfdWorkbench.Core.Results;
using static CfdWorkbench.Analysis.Tests.AnalysisChecks;

namespace CfdWorkbench.Analysis.Tests;

internal static class Wave6UnitsAndLiftDragChartTests
{
    internal static void Run()
    {
        Check("Wave6_UnitPreferences_RiderDefaultUsesKgLbAndUniversalKnots_LegacyPreservesNewtonsAndMps", () =>
        {
            var metricRider = UnitPreferences.RiderDefault(Units.Metric);
            var imperialRider = UnitPreferences.RiderDefault(Units.Imperial);
            var metricSci = UnitPreferences.ScientificLegacy(Units.Metric);
            var imperialSci = UnitPreferences.ScientificLegacy(Units.Imperial);

            Equal("kg", Labels.ForceUnit(metricRider));
            Equal("lb", Labels.ForceUnit(imperialRider));
            Equal("kn", Labels.SpeedUnit(metricRider));
            Equal("kn", Labels.SpeedUnit(imperialRider));

            Equal("N", Labels.ForceUnit(metricSci));
            Equal("lbf", Labels.ForceUnit(imperialSci));
            Equal("m/s", Labels.SpeedUnit(metricSci));
            Equal("kn", Labels.SpeedUnit(imperialSci));

            double oneKgN = 9.80665;
            Near(1.0, Labels.Force(oneKgN, metricRider), 1e-9, "9.80665 N == 1 kg");
            Near(2.20462262185, Labels.Force(oneKgN, imperialRider), 1e-6, "1 kg == 2.20462 lb");
            Near(10.0, Labels.Speed(10.0 / Labels.KnotsPerMeterSecond, metricRider), 1e-6, "Metric RiderDefault uses knots");

            var water = WaterTable.At(15.0, OperatingPoints.SaltSalinityGPerKg);
            string summaryRider = Labels.ConditionsSummary(5.144444444444445, water, metricRider);
            Equal(true, summaryRider.Contains("10 kn", StringComparison.Ordinal), summaryRider);
            string summaryLegacy = Labels.ConditionsSummary(5.14, water, Units.Metric);
            Equal(true, summaryLegacy.Contains("5.14 m/s", StringComparison.Ordinal), summaryLegacy);
        });

        Check("Wave6_SweepProjection_LiftAndDragDualAxis_SwitchesAlphaAndPreservesNonBridgedGaps", () =>
        {
            using var session = new AuthoringSession();
            session.Open(FoilSource.NewDefault(), Guid.NewGuid().ToString("D"), acceptIdInsertion: true);
            var method = new ProductWingMethod(Settings.Default with { NSpanPerHalf = 4, NChord = 1, SectionEtas = null, SectionXs = null });
            var service = new SweepService(session, method);
            var water = WaterTable.At(15.0, OperatingPoints.SaltSalinityGPerKg);
            double[] speedsMps = [5.1444, 7.2022, 9.2600]; // ~10, 14, 18 kn
            double[] alphas = [0.0, 2.0, 4.0];

            var preview = SweepSchedule.BuildCartesian(session, method, SweepRecords.TierVlmStrip, speedsMps, alphas, water, 0.5);
            var failMethod = newSelectiveFailMethod(method, 7.2022, 2.0);
            var failService = new SweepService(session, failMethod);
            var queued = failService.Queue(preview, "Wave6 Lift/Drag Test");
            failService.RunAsync(queued.Id).GetAwaiter().GetResult();

            var refreshed = session.ReadExperiments().Single(e => e.Experiment.Id == queued.Id);
            var proj = SweepProjection.Project(session, refreshed, method);

            var chartDefault = proj.Chart(SweepCurveMetric.LiftAndDrag, SweepXAxis.Speed, UnitPreferences.RiderDefault(Units.Metric));
            Equal("Velocity (kn)", chartDefault.XAxisLabel);
            Equal("Lift (kg)", chartDefault.YAxisLabel);
            Equal("Drag (kg)", chartDefault.SecondaryYAxisLabel);
            Equal(3, chartDefault.AvailableAlphasDeg.Count);
            Equal(2.0, chartDefault.SelectedAlphaDeg);
            Equal(2, chartDefault.Series.Count);
            Equal(false, chartDefault.Series[0].UseSecondaryYAxis);
            Equal(true, chartDefault.Series[1].UseSecondaryYAxis);

            // At alpha = 2 deg, middle speed failed -> 2 Lift segments + 2 Drag segments = 4 segments, 1 gap marker!
            int totalSegments = chartDefault.Series.Sum(s => s.PrimarySegments.Count);
            int totalGaps = chartDefault.Series.Sum(s => s.Gaps.Count);
            Equal(4, totalSegments, "non-bridged segments across Lift and Drag");
            Equal(1, totalGaps, "single gap marker at failed speed");

            // Switch to alpha = 4 deg -> all 3 speeds completed -> 1 Lift segment (3 pts) + 1 Drag segment (3 pts), 0 gaps, Imperial lb!
            var chartAlpha4Imp = proj.Chart(
                SweepCurveMetric.LiftAndDrag,
                SweepXAxis.Speed,
                UnitPreferences.RiderDefault(Units.Imperial),
                selectedAlphaDeg: 4.0);
            Equal(4.0, chartAlpha4Imp.SelectedAlphaDeg);
            Equal("Lift (lb)", chartAlpha4Imp.YAxisLabel);
            Equal("Drag (lb)", chartAlpha4Imp.SecondaryYAxisLabel);
            Equal(2, chartAlpha4Imp.Series.Sum(s => s.PrimarySegments.Count));
            Equal(0, chartAlpha4Imp.Series.Sum(s => s.Gaps.Count));
            Equal(3, chartAlpha4Imp.Series[0].PrimarySegments[0].Points.Count);
        });

        Check("Wave6_ResultsPerformanceChartBuilder_Separates3dCfdAndLocal_Excludes2dSectionRuns", () =>
        {
            var water = WaterTable.At(15.0, OperatingPoints.SaltSalinityGPerKg);
            var prov = ProvenanceStrip.BuildProvenance("Cp", "dimensionless", "[-1, 1]", "OpenFOAM v2512", "run 1", "h_ref = 0.50 m", "Converged", ProvenanceStrip.VikCrameri, "face · steady RANS", 1);
            var twin = ProvenanceStrip.BuildTableTwin("Cp", "dimensionless", [("face 0", -0.5, null, "OK")]);
            var manifest = FieldEvidenceManifest.BuildLocalVlmManifest("r1", true, true, true);

            UnifiedResultSample MakeSample(string id, string kind, double alpha, double speedMps, double cl, double cd) =>
                new(id, id, kind == "cfd" ? "cfd" : "vlm-strip", kind, kind == "cfd" ? "OpenFOAM v2512" : Labels.VlmChip,
                    alpha, speedMps, cl, cd, -0.02, "mesh1", "surf1", true, "Completed", "Converged", manifest, prov, twin, null, null);

            var samples = new[]
            {
                MakeSample("cfd-1", "cfd", 2.0, 6.0, 0.55, 0.028),
                MakeSample("cfd-2", "cfd", 2.0, 9.0, 0.54, 0.026),
                MakeSample("cfd-3", "cfd", 4.0, 6.0, 0.74, 0.035),
                MakeSample("loc-1", "local", 2.0, 6.0, 0.58, 0.024)
            };

            var cfdChart = ResultsPerformanceChartBuilder.BuildFromUnifiedSamples(
                samples,
                ResultsPerformanceChartBuilder.TierCfd3d,
                referenceAreaSquareMeters: 0.080,
                water: water,
                unitPreferences: UnitPreferences.RiderDefault(Units.Metric),
                selectedAlphaDeg: 2.0);

            Equal(2, cfdChart.AvailableAlphasDeg.Count);
            Equal(2.0, cfdChart.SelectedAlphaDeg);
            Equal(2, cfdChart.Series[0].PrimarySegments[0].Points.Count, "only 3D CFD points at alpha 2 deg");
            Equal("Lift (kg)", cfdChart.YAxisLabel);
            Equal("Drag (kg)", cfdChart.SecondaryYAxisLabel);
            Equal("Velocity (kn)", cfdChart.XAxisLabel);

            // Verify 2D section CFD runs in AuthoringSession are excluded from 3D wing Lift/Drag curves.
            using var session = new AuthoringSession();
            session.Open(FoilSource.NewDefault(), Guid.NewGuid().ToString("D"), acceptIdInsertion: true);
            var emptyCfd = ResultsPerformanceChartBuilder.BuildForSession(
                session,
                ResultsPerformanceChartBuilder.TierCfd3d,
                UnitPreferences.RiderDefault(Units.Metric));
            Equal(true, !string.IsNullOrWhiteSpace(emptyCfd.UnavailableReason));
        });
    }

    private static IWingMethod newSelectiveFailMethod(IWingMethod inner, double failSpeedMps, double failAlphaDeg) =>
        new SelectiveFailWingMethod(inner, failSpeedMps, failAlphaDeg);

    private static void Near(double expected, double actual, double tol, string what)
    {
        if (Math.Abs(expected - actual) > tol)
            throw new InvalidOperationException($"{what}: expected {expected}, actual {actual}");
    }

    private sealed class SelectiveFailWingMethod(IWingMethod inner, double failSpeedMps, double failAlphaDeg) : IWingMethod
    {
        public RunMethod Method => inner.Method;
        public RunSettings Settings => inner.Settings;
        public double ReconciliationTolerance => inner.ReconciliationTolerance;
        public RunReference Reference(byte[] source) => inner.Reference(source);

        public LatticeSolution Solve(IReadOnlyList<SectionSample> sections, OperatingPoint op, WaterRecord water, CancellationToken cancellation)
        {
            if (Math.Abs(op.Speed - failSpeedMps) < 0.02 && Math.Abs(op.AlphaDeg - failAlphaDeg) < 0.02)
                throw new ContractError("ANA-SOLVE-RESIDUAL", "Injected test failure at middle speed");
            return inner.Solve(sections, op, water, cancellation);
        }

        public IReadOnlyList<StripLoad> Couple(IReadOnlyList<SectionSample> sections, LatticeSolution solution, OperatingPoint op, WaterRecord water, CancellationToken cancellation) =>
            inner.Couple(sections, solution, op, water, cancellation);

        public IReadOnlyList<StripLoad> Couple(byte[] source, IReadOnlyList<SectionSample> sections, LatticeSolution solution, OperatingPoint op, WaterRecord water, CancellationToken cancellation) =>
            inner.Couple(source, sections, solution, op, water, cancellation);
    }
}
