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

            // Verify 2D section CFD runs in AuthoringSession are excluded from 3D wing Lift/Drag curves while 3D wing runs are plotted.
            using var session = new AuthoringSession();
            session.Open(FoilSource.NewDefault(), Guid.NewGuid().ToString("D"), acceptIdInsertion: true);
            var op6 = OperatingPoints.Custom(6.0, 2.0, 0.50);
            var op9 = OperatingPoints.Custom(9.0, 2.0, 0.50);
            var now = DateTimeOffset.UtcNow;

            static IReadOnlyList<CfdWorkbench.Core.CfdRun.CfdRunStateEvent> CompletedEvents(string runId, DateTimeOffset ts)
            {
                IReadOnlyList<CfdWorkbench.Core.CfdRun.CfdRunStateEvent> ev = [CfdWorkbench.Core.CfdRun.CfdRunStateMachine.CreatePending(runId, ts)];
                ev = CfdWorkbench.Core.CfdRun.CfdRunStateMachine.AppendEvent(ev, CfdWorkbench.Core.CfdRun.CfdRunState.Readiness, ts);
                ev = CfdWorkbench.Core.CfdRun.CfdRunStateMachine.AppendEvent(ev, CfdWorkbench.Core.CfdRun.CfdRunState.Meshing, ts);
                ev = CfdWorkbench.Core.CfdRun.CfdRunStateMachine.AppendEvent(ev, CfdWorkbench.Core.CfdRun.CfdRunState.MeshGate, ts);
                ev = CfdWorkbench.Core.CfdRun.CfdRunStateMachine.AppendEvent(ev, CfdWorkbench.Core.CfdRun.CfdRunState.Solving, ts);
                ev = CfdWorkbench.Core.CfdRun.CfdRunStateMachine.AppendEvent(ev, CfdWorkbench.Core.CfdRun.CfdRunState.Harvesting, ts);
                return CfdWorkbench.Core.CfdRun.CfdRunStateMachine.AppendEvent(ev, CfdWorkbench.Core.CfdRun.CfdRunState.Completed, ts);
            }

            var sectionModel = CfdWorkbench.Analysis.CfdRun.CfdCaseModels.Section(session, 0, op6, water);
            string secRunId = Guid.NewGuid().ToString("D");
            var sec = sectionModel.Section!;
            session.RecordCfdRun(CfdWorkbench.Core.CfdRun.CfdRunRecords.Seal(new CfdWorkbench.Core.CfdRun.CfdRunRecord(
                secRunId, null, null, 0, sectionModel.ComputeCaseKey(), "", sectionModel.ComputeCaseModelHash(), sectionModel.ComputeMeshHash(),
                sectionModel.BackendPin, sectionModel.Inputs, water, op6, sectionModel.Reference, null,
                new CfdWorkbench.Core.CfdRun.ResidualSummary(1e-4, 0.45, 0.012, -0.02, 1e-4, 3e-5, 1e-3, 2e-4, 25, 0, false, true),
                new CfdWorkbench.Core.CfdRun.CfdRunResources(50_000, 1, 500, 5, 64_000_000), null, CompletedEvents(secRunId, now))
            {
                Section = new CfdWorkbench.Core.CfdRun.CfdSectionSummary(sec.Station, sec.Eta, sec.ChordMeters, sec.DepthMeters, sec.TwistDegrees, sec.DatBlake3, sec.Recipe)
            }));

            var only2d = ResultsPerformanceChartBuilder.BuildForSession(
                session,
                ResultsPerformanceChartBuilder.TierCfd3d,
                UnitPreferences.RiderDefault(Units.Metric));
            Equal(true, !string.IsNullOrWhiteSpace(only2d.UnavailableReason), "2D section run alone must be excluded from 3D wing chart");

            var wingModel9 = CfdWorkbench.Analysis.CfdRun.CfdCaseModels.WingRun(session, op9, water);
            string wingRunId = Guid.NewGuid().ToString("D");
            session.RecordCfdRun(CfdWorkbench.Core.CfdRun.CfdRunRecords.Seal(new CfdWorkbench.Core.CfdRun.CfdRunRecord(
                wingRunId, null, null, 0, wingModel9.ComputeCaseKey(), "", wingModel9.ComputeCaseModelHash(), wingModel9.ComputeMeshHash(),
                wingModel9.BackendPin, wingModel9.Inputs, water, op9, wingModel9.Reference, null,
                new CfdWorkbench.Core.CfdRun.ResidualSummary(1e-4, 0.54, 0.025, -0.03, 1e-4, 3e-5, 1e-3, 2e-4, 25, 0, false, true),
                new CfdWorkbench.Core.CfdRun.CfdRunResources(500_000, 4, 1200, 35, 256_000_000), null, CompletedEvents(wingRunId, now.AddSeconds(5)))));

            var with3d = ResultsPerformanceChartBuilder.BuildForSession(
                session,
                ResultsPerformanceChartBuilder.TierCfd3d,
                UnitPreferences.RiderDefault(Units.Metric));
            Equal(null, with3d.UnavailableReason);
            Equal(1, with3d.TableRows.Count, "only the 3D wing run must appear, never the 2D section run");
        });

        Check("Wave6_CouncilContextPacketBuilder_PriorSession_ScrubsProvidersSecretsAndUserPaths", () =>
        {
            var envelopes = new CfdWorkbench.Analysis.WingDesign.CatalogEnvelopeEvaluator();
            var builder = new CfdWorkbench.Analysis.WingDesign.CouncilContextPacketBuilder(envelopes);
            var req = new CfdWorkbench.Core.WingDesign.WingBriefRequest("wingfoil-surf", null, 85.0, 8.0, [11.0, 15.0, 21.0], 0.45, 0.85, 0.072);
            var brief = CfdWorkbench.Core.WingDesign.WingBriefCompiler.Compile(req);
            var strategist = new CfdWorkbench.Analysis.WingDesign.OfflineWingStrategist(envelopes);
            var strategy = strategist.Strategize(brief, 2, 3, 42, CancellationToken.None);
            var baseline = new CfdWorkbench.Core.WingDesign.WingGoalSeekReport(
                1, "wing-goal-seek", "verified", brief.BriefBlake3, strategy.StrategyBlake3,
                brief, 42, 1, 15, "completed", 0, 0, "1.0", [], 0.0);

            string winHome = string.Concat("C:", "\\", "Users", "\\", "sample");
            string fwdHome = string.Concat("C:", "/", "Users", "/", "sample");
            string wslHome = string.Concat("/mnt/c/", "Users", "/sample");
            string nixHome = string.Concat("/", "home", "/sample");
            var prior = new CfdWorkbench.Core.Studio.StudioCouncilPriorContext(
                SessionId: "11111111-1111-1111-1111-111111111111",
                PriorTurnCount: 2,
                LastOutcome: "OpenAI and Gemini vetoed tip-lift",
                LastSelectedCandidateSlug: $"openai-cand-{winHome}\\foil.cfdw",
                PriorStandingVetoes: [$"Anthropic veto with sk-secretKeyTokenValue1234567890 at {fwdHome}/wing.cfdw"],
                PriorAppliedRepairs: [$"Grok applied SetWashout(-0.8) from {wslHome}/case and {nixHome}/run"],
                RecentPromptSummaries: ["Bearer secretBearerToken1234567890 design with Claude and GPT"]);

            var packet = builder.Build(brief, strategy, baseline, 42, CfdWorkbench.Core.WingDesign.CouncilMode.StructuredOnly, CfdWorkbench.Analysis.WingDesign.CouncilStageTemplates.Versions, CancellationToken.None, prior);
            string json = packet.CanonicalText;
            Equal(true, json.Contains("\"sessionContext\":", StringComparison.Ordinal));
            Equal(false, json.Contains("OpenAI", StringComparison.OrdinalIgnoreCase));
            Equal(false, json.Contains("Gemini", StringComparison.OrdinalIgnoreCase));
            Equal(false, json.Contains("Anthropic", StringComparison.OrdinalIgnoreCase));
            Equal(false, json.Contains("Grok", StringComparison.OrdinalIgnoreCase));
            Equal(false, json.Contains("sk-secretKeyTokenValue", StringComparison.Ordinal));
            Equal(false, json.Contains("secretBearerToken", StringComparison.Ordinal));
            Equal(false, json.Contains("sample", StringComparison.OrdinalIgnoreCase));
            Equal(true, json.Contains("[MODEL]", StringComparison.Ordinal));
            Equal(true, json.Contains("[REDACTED_SECRET]", StringComparison.Ordinal));
            Equal(true, json.Contains("[REDACTED_HOME]", StringComparison.Ordinal));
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
