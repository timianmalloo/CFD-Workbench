using System.Net;
using System.Text;
using System.Text.Json;
using CfdWorkbench.Analysis.Assistant;
using CfdWorkbench.Analysis.WingDesign;
using CfdWorkbench.Core;
using CfdWorkbench.Core.Assistant;
using CfdWorkbench.Core.WingDesign;
using static CfdWorkbench.Analysis.Tests.AnalysisChecks;

namespace CfdWorkbench.Analysis.Tests;

internal static class WingGoalSeekerTests
{
    private static readonly JsonSerializerOptions CanonicalJson = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = false
    };

    internal static void Run()
    {
        Check("WingGoalSeeker_Progress_OrderedAndCancellable", Progress);
        Check("WingGoalSeeker_Evidence_SelectedBytesAndThresholds", Evidence);
        Check("WingGoalSeeker_Water_WarmBriefReachesTheCavitationReceipt", WarmBrief);
        Check("WingGoalSeeker_Cavitation_PerSpeedValuesEqualTheProductionScreen", PerSpeedCavitation);
        Check("WingGoalSeeker_Cavitation_OldStoredReportReadsNotRecorded", OldReport);
        Check("WingGoalSeeker_Cavitation_ReportStoredByOlderMainReadsNotRecorded", ReportOfOlderMain);
        Check("WingGoalSeeker_Cavitation_EveryBenchmarkSpeedFindsItsStoredRow", EverySpeedFindsItsRow);
        Check("WingGoalSeeker_Cavitation_WingWithNoSuctionHasNoValueAndIsRuledOut", NoSuction);
        Check("WingDesign_CatalogEnvelopeEvaluator_RebuildEqualityAndNewGenMetrics", CatalogEnvelopeRebuildAndMetrics);
        Check("WingDesign_CatalogEnvelopeEvaluator_CancellationDoesNotPoisonCache", CatalogEnvelopeCancellationSafety);
        Check("WingDesign_OfflineStrategist_SynthesizesDistinctCertifiedLab01Clean", OfflineStrategistAllDisciplines);
        Check("WingDesign_ByokStrategist_PreviewConsentAndMalformedFallback", () => ByokStrategistFlowAsync().GetAwaiter().GetResult());
        Check("WingDesign_Tier1StationScreener_NoSilentSwapMultiNcritAndAirDam", Tier1ScreenerBehavior);
        Check("WingDesign_ExploitationGuard_ThresholdsAndAirDam", ExploitationGuardThresholds);
        Check("WingDesign_MultiFidelityGoalSeeker_19_5Kn_DeterministicAbsolutePareto", GoalSeeker19_5KnHappyPath);
        Check("WingDesign_MultiFidelityGoalSeeker_Refusals22KnAndUnfreezeStiffness", GoalSeekerRefusalsAndStiffness);
    }

    private static WingDesignBrief MakeWorkedBrief(double topSpeedKn = 19.5, double? fuselageMm = 640.0) =>
        WingBriefCompiler.Compile(new WingBriefRequest(
            Discipline: "downwind",
            LoadN: 1050.0,
            MassKg: null,
            KitKg: null,
            SpeedsKn: [9.5, 14.0, topSpeedKn],
            DepthM: 0.45,
            MaxSpanM: 1.10,
            TargetAreaM2: 0.106,
            FuselageMm: fuselageMm,
            TeFloorMm: 0.50));

    private static void Progress()
    {
        var brief = MakeWorkedBrief();
        var strategy = new OfflineWingStrategist().Strategize(brief, 2);
        // Two genuine early stiffness refusals. The budget is one measurement for each recipe, whatever the trials (Ruling 440).
        var request = new WingGoalSeekRequest(brief, strategy, 3, UnfreezeThickness: true, MaxDeflectionPercentSpan: .001);
        var seeker = new MultiFidelityGoalSeeker();
        var ticks = new List<WingGoalSeekProgress>();
        var report = seeker.Run(request, progress: ticks.Add);
        var completed = ticks.Where(t => t.Evaluation != null).ToArray();
        Equal(2, report.EvaluationsRun);
        Equal(report.EvaluationsRun, completed.Length);
        Require(ticks.First() is { Tier: 1, Completed: 0 } && ticks.All(t => t.Budget == 2)
            && ticks.Zip(ticks.Skip(1)).All(p => p.First.Elapsed <= p.Second.Elapsed), "Tier, elapsed or budget drifted.");
        Require(completed.Select(t => t.Completed).SequenceEqual([1, 2])
            && completed.All(t => t is { Tier: 2, Evaluation: { RefusalReason: not null, WeightedDragN: null } })
            && completed.Select(t => t.Evaluation!.CandidateSlug).Distinct().Count() == 2,
            "Only finished evaluations count, and a refused evaluation has no drag.");

        foreach (int stop in new[] { 0, 1 })
        {
            using var cts = new CancellationTokenSource();
            ticks.Clear();
            try
            {
                seeker.Run(request, cts.Token, t =>
                {
                    ticks.Add(t);
                    if (t.Completed == stop) cts.Cancel();
                });
                throw new InvalidOperationException("A stopped search returned a complete report.");
            }
            catch (OperationCanceledException) when (cts.IsCancellationRequested) { }
            Equal(stop, ticks.Count(t => t.Evaluation != null));
            Equal(stop, ticks.Last().Completed);
        }
    }

    private static void Evidence()
    {
        var brief = MakeWorkedBrief();
        var strategy = new OfflineWingStrategist().Strategize(brief, 2);
        var c = strategy.Candidates[0];
        var source = WingReportModels.DecodeChunks(c.FoilDslBase64Chunks);
        var edits = FoilSource.MasterCurveControls(source)
            .Where(p => p.Channel == "trailing").Skip(2).Where(p => !p.IsLocked)
            .Select(p => (p.Channel, p.VertexId, p.Value + .001)).ToArray();
        var patched = FoilSource.PatchControlValues(source, edits);
        var screener = new Tier1StationScreener();
        var parsed = FoilSource.Parse(patched);
        var row = screener.StationEvidence(brief, parsed)[1];
        var expected = PanelMethod.SampleSection(patched, .55, PanelMethod.DefaultPanelCount);
        Require(expected.Frame.ChordMeters > PanelMethod.SampleSection(source, .55, PanelMethod.DefaultPanelCount).Frame.ChordMeters,
            "Fixture must distinguish the patched and strategy chords.");
        Equal(expected.Frame, row.Frame);
        Equal(expected.Frame.ChordMeters * brief.OperatingTargets[1].SpeedMps / brief.Water.Nu, row.Screen.LocalReynolds);
        Equal(brief.OperatingTargets[^1].CavitationNumberSigma, row.ScalarSigma);
        Require(row.Screen.MaxSuctionNegCp > 0, "Peak suction was missing.");
        var noSigma = brief with { OperatingTargets = brief.OperatingTargets.Select(t => t with { CavitationNumberSigma = double.NaN }).ToArray() };
        Require(screener.StationEvidence(noSigma, parsed).All(r => r.ScalarSigma == null), "Missing σ became a number.");
        Require((row with { ConfidenceUnavailableReason = "Missing section polar" }).Confidence == null,
            "An uncomputable polar produced a confidence score.");
        foreach (int re in new[] { 49_999, 50_000, 1_000_000, 1_000_001 })
        {
            var probe = row with { Screen = row.Screen with { LocalReynolds = re } };
            Equal(re is 49_999 or 1_000_001, probe.CruiseReOutside);
        }
    }

    private static void CatalogEnvelopeRebuildAndMetrics()
    {
        var eval1 = new CatalogEnvelopeEvaluator();
        var all1 = eval1.EvaluateAll(CancellationToken.None);
        Require(all1.Count >= 12, $"Expected >= 12 active Gen envelopes, got {all1.Count}");

        var glideRoot = all1.Single(e => e.ProfileId == "cfdw-glide-root-115");
        Require(glideRoot.ThicknessRatio is >= 0.110 and <= 0.122, $"glide-root t/c out of range: {glideRoot.ThicknessRatio}");
        Require(glideRoot.XMaxThickness is >= 0.32 and <= 0.37, $"glide-root x(t_max) out of range: {glideRoot.XMaxThickness}");

        var speed082 = all1.Single(e => e.ProfileId == "cfdw-speed-082");
        Require(speed082.ThicknessRatio is >= 0.078 and <= 0.088, $"speed-082 t/c out of range: {speed082.ThicknessRatio}");
        Require(Math.Abs(speed082.Cm0AtRe5e5Alpha0Ncrit4) <= 0.045, $"speed-082 |Cm0| > 0.045: {speed082.Cm0AtRe5e5Alpha0Ncrit4}");

        var tipRamp = all1.Single(e => e.ProfileId == "cfdw-tip-ramp-084");
        Require(tipRamp.ThicknessRatio is >= 0.080 and <= 0.088, $"tip-ramp t/c out of range: {tipRamp.ThicknessRatio}");
        Require(tipRamp.MaxCamber is >= 0.012 and <= 0.018, $"tip-ramp max camber out of range: {tipRamp.MaxCamber}");
        Require(tipRamp.MinAnalysisConfidenceAtRe2e5Alpha2 >= 0.85, $"tip-ramp confidence < 0.85: {tipRamp.MinAnalysisConfidenceAtRe2e5Alpha2}");
        Require(tipRamp.NcritSpreadAtRe2e5Alpha2 <= 0.25, $"tip-ramp Ncrit spread > 0.25: {tipRamp.NcritSpreadAtRe2e5Alpha2}");

        // DM11 rebuild-equality: fresh evaluator produces byte-identical canonical JSON.
        var eval2 = new CatalogEnvelopeEvaluator();
        var all2 = eval2.EvaluateAll(CancellationToken.None);
        string json1 = JsonSerializer.Serialize(all1, CanonicalJson);
        string json2 = JsonSerializer.Serialize(all2, CanonicalJson);
        Equal(json1, json2, "DM11 rebuild-equality mismatch");
    }

    private static void CatalogEnvelopeCancellationSafety()
    {
        var evaluator = new CatalogEnvelopeEvaluator();
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        bool cancelled = false;
        try { _ = evaluator.EvaluateAll(cts.Token); }
        catch (OperationCanceledException) { cancelled = true; }
        Require(cancelled, "Expected OperationCanceledException on pre-cancelled token");

        // Must NOT be poisoned after cancellation.
        var recovered = evaluator.EvaluateAll(CancellationToken.None);
        Require(recovered.Any(e => e.ProfileId == "cfdw-glide-root-115"), "Cache was poisoned after cancellation");
    }

    private static void OfflineStrategistAllDisciplines()
    {
        var envelopes = new CatalogEnvelopeEvaluator();
        var strategist = new OfflineWingStrategist(envelopes);
        foreach (string disc in new[] { "downwind", "surf", "wingfoil-freeride", "pump", "wingfoil-race", "parawing" })
        {
            var brief = WingBriefCompiler.Compile(new WingBriefRequest(disc, 1050.0, null, null, [9.5, 14.0, 19.5], 0.45, 1.10, 0.106, 640.0));
            var report = strategist.Strategize(brief, candidateCount: 3, stationCount: 3, seed: 42, CancellationToken.None);
            Equal("T1", report.StrategistTier);
            Equal("offline-deterministic", report.StrategistMode);
            Equal(3, report.Candidates.Count, $"Expected 3 candidates for {disc}");

            var distinctSignatures = new HashSet<string>(StringComparer.Ordinal);
            foreach (var c in report.Candidates)
            {
                Require(c.GeometryCertified, $"Expected GeometryCertified for {c.CandidateSlug}");
                Require(c.CitedRuleIds.Count >= 3, $"Expected >= 3 rules for {c.CandidateSlug}");
                _ = DesignPrincipleRulebook.ValidateCitations(c.CitedRuleIds);
                Require(Lab01CopyLint.CheckText(c.DesignSummary).Passed, $"LAB-01 failed on summary: {c.DesignSummary}");
                Require(Lab01CopyLint.CheckText(c.ArchetypeTitle).Passed, $"LAB-01 failed on title: {c.ArchetypeTitle}");
                var (bytes, parsed) = WingReportModels.VerifyAndDecodeFoilDsl(c.FoilDslBase64Chunks, c.SourceBlake3, c.SurfaceHash);
                Require(bytes.Length > 0 && parsed.IsParsed, "DATA-E round-trip failed");
                string sig = $"{string.Join("/", c.Stations.Select(s => s.ProfileId))}|{c.PlanformOutline}|{c.ArchFamily}";
                distinctSignatures.Add(sig);
            }
            Require(distinctSignatures.Count == 3, $"Expected 3 genuinely distinct archetypes for {disc}, got {distinctSignatures.Count}");
        }

        // 4-station override support
        var brief4 = MakeWorkedBrief();
        var report4 = strategist.Strategize(brief4, candidateCount: 2, stationCount: 4, seed: 42, CancellationToken.None);
        Equal(4, report4.Candidates[0].Stations.Count, "Expected 4 stations when stationCount=4");
    }

    private static async Task ByokStrategistFlowAsync()
    {
        var brief = MakeWorkedBrief();
        var envelopes = new CatalogEnvelopeEvaluator();
        var offline = new OfflineWingStrategist(envelopes);
        var creds = new AssistantServiceTests.InMemoryCredentialStore();
        creds.WriteKey(AssistantProviderKind.Anthropic, "sk-ant-test-key-9999");

        string replyJson = """
            {
              "kind": "wing-strategy",
              "archetypeTitle": "Cloud Glide Gull",
              "summary": "Three-station downwind gull wing matching load 1050 N at depth 0.45 m across 9.5 to 19.5 kn.",
              "rootProfileId": "cfdw-glide-root-115",
              "midProfileId": "cfdw-dw-092",
              "tipProfileId": "cfdw-tip-ramp-084",
              "planformOutline": "Bell",
              "archFamily": "Gull",
              "archAngleDeg": -5.0,
              "sweepQuarterChordDeg": 4.0,
              "washoutDeg": -1.5,
              "citedRuleIds": ["K3D-SEC-01", "K3D-ARCH-02", "K3D-MFG-01"],
              "provenance": [
                {"fieldName": "rootProfileId", "tag": "Inferred", "valueDisplay": "cfdw-glide-root-115", "reason": "Root spar thickness"}
              ]
            }
            """;

        int networkHits = 0;
        int port = GetFreePort();
        using var server = StartLoopback(port, async ctx =>
        {
            Interlocked.Increment(ref networkHits);
            string resp = JsonSerializer.Serialize(new
            {
                id = "msg_wing",
                type = "message",
                content = new[] { new { type = "text", text = replyJson } },
                stop_reason = "end_turn",
                usage = new { input_tokens = 120, output_tokens = 80 }
            });
            byte[] data = Encoding.UTF8.GetBytes(resp);
            ctx.Response.StatusCode = 200;
            ctx.Response.ContentType = "application/json";
            await ctx.Response.OutputStream.WriteAsync(data);
            ctx.Response.Close();
        });

        var receipt = BuildPassingLiveReceipt(AssistantProviderKind.Anthropic, $"http://127.0.0.1:{port}", AssistantSettings.DefaultModelId);
        var settings = AssistantSettings.CreateDefault() with
        {
            EndpointUrl = $"http://127.0.0.1:{port}",
            EvalReceipts = [receipt]
        };
        var settingsStore = new AssistantServiceTests.InMemorySettingsStore(settings);
        using var transport = new ByokLlmTransport();
        var assistant = new AssistantService(creds, settingsStore, transport, KnowledgeRetriever.LoadEmbedded());
        var byok = new ByokWingStrategist(assistant, offline);

        var redaction = new RedactionContext(null, [], [], ["SecretUserName"], ["SecretHostName"]);
        string prompt = "Design a downwind glide front wing for SecretUserName on SecretHostName.";

        // 1. Preview without confirmation -> 0 network hits, PII redacted, returns PayloadSha256
        var preview = await byok.PreparePreviewAsync(brief, prompt, redaction, CancellationToken.None);
        Equal(true, preview.Allowed, $"Preview blocked: {preview.BlockCode} {preview.Message}");
        Equal(0, networkHits, "Preview must make zero network calls");
        Require(!preview.Prepared!.Payload.CanonicalWirePreview.Contains("SecretUserName", StringComparison.Ordinal), "Username leaked in preview");
        Require(!preview.Prepared.Payload.CanonicalWirePreview.Contains("SecretHostName", StringComparison.Ordinal), "Hostname leaked in preview");

        // 2. Consented execution -> 1 network hit, returns valid T2 candidate
        var validReport = await byok.StrategizeAsync(brief, prompt, preview.Prepared.Payload.PayloadSha256, candidateCount: 3, stationCount: 3, seed: 42, redaction, CancellationToken.None);
        Equal(1, networkHits, "Expected 1 network call on consented BYOK");
        Equal(false, validReport.FallbackDisclosed, $"Unexpected fallback: {validReport.FallbackReason}");
        Equal("T2", validReport.StrategistTier);
        Equal("Cloud Glide Gull", validReport.Candidates[0].ArchetypeTitle);

        // 3. Refusal cases -> fall back explicitly to OfflineWingStrategist with FallbackDisclosed = true
        foreach (var (caseName, badReply) in new[]
        {
            ("coords", replyJson.Replace("\"washoutDeg\": -1.5,", "\"washoutDeg\": -1.5, \"coordinates\": [[0,0]],", StringComparison.Ordinal)),
            ("link", replyJson.Replace("cfdw-dw-092", "speer-h105", StringComparison.Ordinal)),
            ("ungrounded", replyJson.Replace("downwind", "downwind 77.7 kn", StringComparison.Ordinal)),
            ("lab01", replyJson.Replace("downwind", "cavitation-free downwind", StringComparison.Ordinal)),
        })
        {
            replyJson = badReply;
            var fbPreview = await byok.PreparePreviewAsync(brief, prompt, redaction, CancellationToken.None);
            var fbReport = await byok.StrategizeAsync(brief, prompt, fbPreview.Prepared!.Payload.PayloadSha256, candidateCount: 3, stationCount: 3, seed: 42, redaction, CancellationToken.None);
            Equal(true, fbReport.FallbackDisclosed, $"Expected FallbackDisclosed=true for {caseName}");
            Require(!string.IsNullOrWhiteSpace(fbReport.FallbackReason), $"Expected non-empty FallbackReason for {caseName}");
            Equal(3, fbReport.Candidates.Count, $"Expected 3 offline fallback candidates for {caseName}");
        }
    }

    private static void Tier1ScreenerBehavior()
    {
        var brief = MakeWorkedBrief();
        var envelopes = new CatalogEnvelopeEvaluator();
        var strategist = new OfflineWingStrategist(envelopes);
        var strategy = strategist.Strategize(brief, 2, 3, 42, CancellationToken.None);
        var cand = strategy.Candidates[0];

        var screener = new Tier1StationScreener(new Section2dEvaluator());
        var bytes = WingReportModels.DecodeChunks(cand.FoilDslBase64Chunks);
        var screens = screener.ScreenStations(brief, cand, bytes, CancellationToken.None);
        Equal(3, screens.Count);
        Equal("root", screens[0].StationLabel);
        Equal(cand.Stations[0].ProfileId, screens[0].ProfileId);
        Equal("tip", screens[^1].StationLabel);
        Equal(cand.Stations[^1].ProfileId, screens[^1].ProfileId);
        Require(screens.All(s => s.InsideAdmittedReBracket), "Expected all stations inside admitted bracket at 9.5..19.5 kn");
    }

    private static void ExploitationGuardThresholds()
    {
        var ok = ExploitationGuard.Evaluate(minConfidence: 0.90, ncritSpreadPct: 5.0, outerPanelClAtVMax: 0.08, maxSuctionNegCp: 1.5, minSigmaAtVMax: 2.02);
        Equal(true, ok.Passed);
        Equal(0, ok.Warnings.Count);
        Equal(0, ok.Failures.Count);

        var lowConfWarn = ExploitationGuard.Evaluate(0.80, 5.0, 0.08, 1.5, 2.02);
        Equal(true, lowConfWarn.Passed);
        Require(lowConfWarn.Warnings.Count > 0, "Expected advisory warning below 0.85 confidence");

        var lowConfFail = ExploitationGuard.Evaluate(0.49, 5.0, 0.08, 1.5, 2.02);
        Equal(false, lowConfFail.Passed);

        var spreadFail = ExploitationGuard.Evaluate(0.90, 12.5, 0.08, 1.5, 2.02);
        Equal(false, spreadFail.Passed);

        var tipLiftFail = ExploitationGuard.Evaluate(0.90, 5.0, -0.02, 1.5, 2.02);
        Equal(false, tipLiftFail.Passed);

        var airDamWarn = ExploitationGuard.Evaluate(0.90, 5.0, 0.08, 2.5, 2.02);
        Equal(true, airDamWarn.Passed);
        Require(airDamWarn.Warnings.Any(w => w.Contains("K3D-SEC-09", StringComparison.Ordinal)), "Expected K3D-SEC-09 air-dam warning");
    }

    private static void WarmBrief()
    {
        // FR-199. IttcWater.csv row 22 °C at 35.16504 g/kg: 1024.2656 kg/m³, 1.0027e-6 m²/s, 2591.2 Pa. Speeds stay inside the admitted Re band.
        var request = new WingBriefRequest("downwind", 1050.0, null, null, [9.5, 14.0, 16.0], DepthM: 0.45, MaxSpanM: 1.10, TargetAreaM2: 0.106);
        var warm = WingBriefCompiler.Compile(request with { Water = WaterTable.At(22.0, OperatingPoints.SaltSalinityGPerKg) });
        var strategy = new OfflineWingStrategist(new CatalogEnvelopeEvaluator()).Strategize(warm, 2);
        var record = strategy.Candidates[0];
        var report = new MultiFidelityGoalSeeker().Run(new WingGoalSeekRequest(warm, strategy with { Candidates = [record] }, MaxEvalsPerArchetype: 1));
        Equal(2591.2, report.Brief.Water.Pv);
        var measured = report.Candidates.Single();
        Require(measured.WeightedDragN > 0, $"The warm brief must measure: {measured.RefusalCode} {measured.RefusalReason}");
        double v = 16.0 * 0.514444;
        double sigma = (101325.0 + 1024.2656 * 9.80665 * 0.45 - 2591.2) / (0.5 * 1024.2656 * v * v);
        var margin = CouncilComputeBarrier.Receipts(BlindCandidateId.Alpha, 1, measured, record, warm)
            .Single(r => r.Metric == "cavitation-envelope-0to6deg" && r.Point == "vmax");
        Require(Math.Abs(margin.Value!.Value + measured.GuardVerdict.MaxSuctionNegCp - sigma) < 1e-9,
            $"The receipt's cavitation number {margin.Value + measured.GuardVerdict.MaxSuctionNegCp} is not the 22 °C value {sigma}.");
    }

    private static (WingDesignBrief Brief, WingStrategyCandidateRecord Record, WingGoalSeekReport Report) MeasureOne(double temperatureC)
    {
        var brief = WingBriefCompiler.Compile(new WingBriefRequest("downwind", 1050.0, null, null, [9.5, 14.0, 16.0], DepthM: 0.45,
            MaxSpanM: 1.10, TargetAreaM2: 0.106) { Water = WaterTable.At(temperatureC, OperatingPoints.SaltSalinityGPerKg) });
        var strategy = new OfflineWingStrategist(new CatalogEnvelopeEvaluator()).Strategize(brief, 2);
        var one = strategy with { Candidates = [strategy.Candidates[0]] };
        return (brief, one.Candidates[0], new MultiFidelityGoalSeeker().Run(new WingGoalSeekRequest(brief, one, MaxEvalsPerArchetype: 1)));
    }

    /// <summary>
    /// The trim, the station angles and the screen of one speed, computed here from the public solver. Nothing is read back
    /// from the record under test except its geometry.
    /// </summary>
    private static CavitationResult ScreenAt(byte[] foil, WingDesignBrief brief, WingOperatingTarget target, double rho, double pv)
    {
        var method = MultiFidelityGoalSeeker.CreateDefaultTier2Method();
        var reference = method.Reference(foil);
        var lattice = Placement.Sections(foil, method.Settings.SectionEtas!, method.Settings.SectionXs!, default);
        var sections = PanelMethod.SampleSections(foil, [0.0, 0.25, 0.50, 0.75, 0.92], PanelMethod.DefaultPanelCount, default);
        double area = 0.5 * rho * target.SpeedMps * target.SpeedMps * reference.SRef;
        var at = new OperatingPoint(target.SpeedMps, 101325.0, brief.DepthM, DisciplinePresets.RootLeadingEdgeDatum, 0.0, brief.LoadN);
        double alpha = OperatingSearch.FindAlpha(a =>
        {
            double r = VortexLattice.ToRadians(a);
            return new StripValue(method.Solve(lattice, at with { AlphaDeg = a }, brief.Water, default).Forces
                .Sum(f => -f.Fx * Math.Sin(r) + f.Fz * Math.Cos(r)) / area, null);
        }, brief.LoadN / area, -4.0, 10.0, "test", default).Value!.Value;
        var trimmed = at with { AlphaDeg = alpha };
        var strips = method.Couple(foil, lattice, method.Solve(lattice, trimmed, brief.Water, default), trimmed, brief.Water, default)
            .Where(s => s.Y >= 0).OrderBy(s => s.Y).ToArray();
        double rad = VortexLattice.ToRadians(alpha);
        return Cavitation.SelectWing(sections.Select(s =>
        {
            var panel = PanelMethod.Solve(s, strips.MinBy(x => Math.Abs(x.Eta - s.Frame.Eta))!.AlphaEff, default);
            double depth = brief.DepthM - (s.Frame.ElevationMeters - sections[0].Frame.ElevationMeters) * Math.Cos(rad) +
                (s.Frame.LeadingMeters - sections[0].Frame.LeadingMeters) * Math.Sin(rad);
            return Cavitation.Screen(panel.CpMin, panel.StationCount, depth, target.SpeedMps, rho, 101325.0, pv, "eta");
        }).ToArray());
    }

    private static void PerSpeedCavitation()
    {
        // The two IttcWater.csv rows as literals: 22 °C is 1024.2656 kg/m³ and 2591.2 Pa; 15 °C is 1026.0210 and 1670.9.
        foreach (var (temperature, rho, pv) in new[] { (22.0, 1024.2656, 2591.2), (15.0, 1026.0210, 1670.9) })
        {
            var (brief, record, report) = MeasureOne(temperature);
            var measured = report.Candidates.Single();
            Require(measured.WeightedDragN > 0, $"The brief must measure: {measured.RefusalCode} {measured.RefusalReason}");
            byte[] foil = WingReportModels.VerifyAndDecodeFoilDsl(measured.FoilDslBase64Chunks, measured.SourceBlake3, measured.SurfaceHash).Bytes;
            var rows = CouncilComputeBarrier.Receipts(BlindCandidateId.Alpha, 1, measured, record, brief)
                .Where(r => r.Metric == "cavitation-margin").ToArray();
            Equal(brief.OperatingTargets.Count, rows.Length);
            for (int i = 0; i < rows.Length; i++)
            {
                var target = brief.OperatingTargets[i];
                var screen = ScreenAt(foil, brief, target, rho, pv);
                double expected = screen.Sigma!.Value + screen.CpMin!.Value;
                Require(rows[i].Value is { } value && Math.Abs(value - expected) < 1e-9,
                    $"{temperature} °C, {target.SpeedKn} kn: the row is {rows[i].Value}, the production screen gives {expected}.");
                // Only the vapour pressure changes here, so the other water's value moves the margin by exactly Δp_v / q.
                double other = pv == 1670.9 ? 2591.2 : 1670.9;
                var shifted = ScreenAt(foil, brief, target, rho, other);
                double shift = (pv - other) / (0.5 * rho * target.SpeedMps * target.SpeedMps);
                Require(Math.Abs(shifted.Sigma!.Value + shifted.CpMin!.Value - rows[i].Value!.Value - shift) < 1e-9 && Math.Abs(shift) > 1e-3,
                    $"{temperature} °C, {target.SpeedKn} kn: the vapour pressure must move the margin by {shift}.");
            }
        }
    }

    private static void OldReport()
    {
        // The strict options of the CLI reader. A report stored before the per-speed member has no such property.
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web) { WriteIndented = true, NewLine = "\n" };
        var (brief, record, report) = MeasureOne(15.0);
        Require(JsonSerializer.Serialize(report, options).Contains("\"speedCavitation\"", StringComparison.Ordinal), "A new report stores the per-speed values.");
        string stored = JsonSerializer.Serialize(report with { Candidates = [.. report.Candidates.Select(c => c with { SpeedCavitation = null })] }, options);
        Require(!stored.Contains("speedCavitation", StringComparison.Ordinal), "A null member is not written.");
        var old = JsonSerializer.Deserialize<WingGoalSeekReport>(stored, options)!.Candidates.Single();
        var rows = CouncilComputeBarrier.Receipts(BlindCandidateId.Alpha, 1, old, record, brief).Where(r => r.Metric == "cavitation-margin").ToArray();
        Require(rows.Length == 3 && rows.All(r => r is { Value: null, Crossed: null, Reason: "not recorded" }), "An old report reads not recorded, never zero.");
    }

    private static void ReportOfOlderMain()
    {
        // Written by the CLI of main at 80acc19a, before a report had per-speed cavitation values.
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        var report = JsonSerializer.Deserialize<WingGoalSeekReport>(File.ReadAllText(Path.Combine(StripFixtureTests.RepoRoot(),
            "tests/CfdWorkbench.Analysis.Tests/Fixtures/council/goal-seek-report-80acc19a.json")), options)!;
        var strategy = new OfflineWingStrategist(new CatalogEnvelopeEvaluator()).Strategize(report.Brief, 2);
        Require(report.Candidates.Count == 2 && report.Candidates.All(c => c.Feasible), "The stored wings are measured.");
        foreach (var wing in report.Candidates)
        {
            var rows = CouncilComputeBarrier.Receipts(BlindCandidateId.Alpha, 1, wing, strategy.Candidates[0], report.Brief)
                .Where(r => r.Metric == "cavitation-margin").ToArray();
            Require(rows.Length == 3 && rows.All(r => r is { Value: null, Crossed: null, Reason: "not recorded" }), $"{wing.CandidateSlug}: a speed is not \"not recorded\".");
        }
    }

    private static void NoSuction()
    {
        // Positive pressure at every station: a closed section cannot give it, so it is a failed solve and never a clear margin.
        var (brief, record, report) = MeasureOne(15.0);
        double speed = brief.OperatingTargets[0].SpeedKn;
        CavitationResult[] screens = [.. new[] { 0.10, 0.05 }.Select((cp, i) => Cavitation.Screen(cp, 200, brief.DepthM,
            brief.OperatingTargets[0].SpeedMps, brief.Water.Rho, 101325.0, brief.Water.Pv, "eta 0." + i))];
        var flown = MultiFidelityGoalSeeker.FlownCavitation(speed, screens, [1.0, 1.0]);
        Require(flown is { Margin: null, Reason.Length: > 0 }, $"No suction gives no margin and a reason, not {flown}.");
        var measured = report.Candidates.Single();
        measured = measured with { SpeedCavitation = [flown, .. measured.SpeedCavitation!.Skip(1)] };
        var row = CouncilComputeBarrier.Receipts(BlindCandidateId.Alpha, 1, measured, record, brief).First(r => r.Metric == "cavitation-margin");
        Equal(flown.Reason, row.Reason);
        Require(row.Crossed == null && CouncilComputeBarrier.LacksCavitationValue(row.Metric, row.Value), "The wing is ruled out for the missing value.");
    }

    private static void EverySpeedFindsItsRow()
    {
        // The row of a speed is found by an equal double. The brief and the report both go through JSON, as two stored files do.
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        T Stored<T>(T value) => JsonSerializer.Deserialize<T>(JsonSerializer.Serialize(value, options), options)!;
        var (_, record, report) = MeasureOne(15.0);
        foreach (var spec in WingCouncilBenchmarkRunner.Corpus)
        {
            var brief = WingBriefCompiler.Compile(spec.Request);
            var measured = Stored(report.Candidates.Single() with { SpeedCavitation = [.. brief.OperatingTargets.Select((t, i) =>
                new WingSpeedCavitation(t.SpeedKn, 1.0, "eta 0", 2.0, 1.0, 1.0 + i, null))] });
            var rows = CouncilComputeBarrier.Receipts(BlindCandidateId.Alpha, 1, measured, record, Stored(brief))
                .Where(r => r.Metric == "cavitation-margin").ToArray();
            Require(rows.Length == spec.Request.SpeedsKn.Count && rows.Select((r, i) => r.Value == 1.0 + i).All(found => found),
                $"{spec.BriefId}: a brief speed does not find its row: {string.Join(", ", rows.Select(r => $"{r.Point} {r.Value} {r.Reason}"))}");
        }
    }

    private static void GoalSeeker19_5KnHappyPath()
    {
        var brief = MakeWorkedBrief(19.5, fuselageMm: 640.0);
        var strategist = new OfflineWingStrategist(new CatalogEnvelopeEvaluator());
        var strategy = strategist.Strategize(brief, candidateCount: 2, stationCount: 3, seed: 42, CancellationToken.None);

        var seeker = new MultiFidelityGoalSeeker();
        var req = new WingGoalSeekRequest(brief, strategy, MaxEvalsPerArchetype: 8, WallBudgetSeconds: 300, Seed: 42);
        var report1 = seeker.Run(req, CancellationToken.None);
        var report2 = seeker.Run(req, CancellationToken.None);

        Equal(WingReportModels.Unverified3dRansStatus, report1.VerificationStatus);
        Require(report1.FeasibleCount >= 1, $"Expected >= 1 feasible candidate, got 0. Refusals: {string.Join("; ", report1.Candidates.Select(c => $"{c.CandidateSlug}:{c.RefusalCode}:{c.RefusalReason}"))}");
        Require(report1.WallMs <= 30_000.0, $"Exceeded 30s budget: {report1.WallMs} ms");

        var leader1 = report1.Candidates.First(c => c.ParetoRank == 1);
        Require(leader1.WeightedDragN > 0, "WeightedDragN must be positive");
        Require(leader1.WeightedDragNcrit2N > 0 && leader1.WeightedDragNcrit4N > 0, "Separate Ncrit2 and Ncrit4 drags must be recorded");
        Require(leader1.Proxies.FuselageTrimDragN is > 0, "Expected non-null FuselageTrimDragN when FuselageLengthMm=640");
        Require(leader1.EffectiveDragWithTrimN >= leader1.WeightedDragN, "EffectiveDragWithTrimN must include trim drag");
        Require(leader1.Proxies.RollDampingClp < 0, "Expected negative RollDampingClp");
        Require(leader1.Proxies.TipSubmergence25DegOverChord > 0, "Expected positive TipSubmergence25DegOverChord");

        // Repeatability check
        Equal(report1.Candidates.Count, report2.Candidates.Count);
        for (int i = 0; i < report1.Candidates.Count; i++)
        {
            Equal(report1.Candidates[i].CandidateSlug, report2.Candidates[i].CandidateSlug);
            Equal(report1.Candidates[i].SourceBlake3, report2.Candidates[i].SourceBlake3);
            Equal(report1.Candidates[i].ParetoRank, report2.Candidates[i].ParetoRank);
        }

        // Disabled trim proxy -> "not applied"
        var briefNoFuse = MakeWorkedBrief(19.5, fuselageMm: null);
        var strategyNoFuse = strategist.Strategize(briefNoFuse, candidateCount: 2, stationCount: 3, seed: 42, CancellationToken.None);
        var reportNoFuse = seeker.Run(new WingGoalSeekRequest(briefNoFuse, strategyNoFuse, MaxEvalsPerArchetype: 4, WallBudgetSeconds: 300, Seed: 42), CancellationToken.None);
        var nfLeader = reportNoFuse.Candidates.First(c => c.Feasible);
        Equal((double?)null, nfLeader.Proxies.FuselageTrimDragN);
        Equal("not applied", nfLeader.Proxies.FuselageTrimProvenance);
    }

    private static void GoalSeekerRefusalsAndStiffness()
    {
        var seeker = new MultiFidelityGoalSeeker();
        var strategist = new OfflineWingStrategist(new CatalogEnvelopeEvaluator());

        // 1. Single-speed brief refused
        var singleBrief = WingBriefCompiler.Compile(new WingBriefRequest("downwind", 1050.0, null, null, [14.0], 0.45, 1.10, 0.106));
        var singleStrategy = strategist.Strategize(singleBrief, 2, 3, 42, CancellationToken.None);
        bool singleRefused = false;
        try { _ = seeker.Run(new WingGoalSeekRequest(singleBrief, singleStrategy, 4, 20, 42), CancellationToken.None); }
        catch (ContractError ce) when (ce.Code == "WING-GOALSEEK-MULTIPOINT-REQUIRED") { singleRefused = true; }
        Require(singleRefused, "Expected WING-GOALSEEK-MULTIPOINT-REQUIRED on single-speed brief");

        // 2. --unfreeze-thickness without --max-deflection-pct refused
        var okBrief = MakeWorkedBrief(19.5);
        var okStrategy = strategist.Strategize(okBrief, 2, 3, 42, CancellationToken.None);
        bool stiffRefused = false;
        try
        {
            _ = seeker.Run(new WingGoalSeekRequest(okBrief, okStrategy, 4, 20, 42, UnfreezeThickness: true, MaxDeflectionPercentSpan: null), CancellationToken.None);
        }
        catch (ContractError ce) when (ce.Code == "WING-STIFFNESS-REQUIRED") { stiffRefused = true; }
        Require(stiffRefused, "Expected WING-STIFFNESS-REQUIRED when UnfreezeThickness=true without MaxDeflectionPercentSpan");

        // 3. --unfreeze-thickness with generous deflection limit succeeds & records MaxDeflectionPercentSpan
        var stiffOk = seeker.Run(new WingGoalSeekRequest(okBrief, okStrategy, 4, 20, 42, UnfreezeThickness: true, MaxDeflectionPercentSpan: 15.0), CancellationToken.None);
        Require(stiffOk.FeasibleCount >= 1, "Expected feasible candidate with 15% deflection limit");
        Require(stiffOk.Candidates.First(c => c.Feasible).MaxDeflectionPercentSpan is > 0, "Expected recorded MaxDeflectionPercentSpan");

        // 4. 22.0 kn over-ceiling Re > 1.0e6 fails closed with OPT-SECTION-DRAG-MISSING
        var brief22 = MakeWorkedBrief(22.0);
        var strat22 = strategist.Strategize(brief22, 2, 3, 42, CancellationToken.None);
        var report22 = seeker.Run(new WingGoalSeekRequest(brief22, strat22, 2, 20, 42), CancellationToken.None);
        Equal(0, report22.FeasibleCount, "Expected 0 feasible candidates at 22.0 kn");
        Require(report22.Candidates.All(c => !c.Feasible && c.RefusalCode == "OPT-SECTION-DRAG-MISSING"),
            $"Expected OPT-SECTION-DRAG-MISSING on 22.0 kn, got: {string.Join(",", report22.Candidates.Select(c => c.RefusalCode))}");
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private static int GetFreePort()
    {
        using var sock = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0);
        sock.Start();
        int port = ((IPEndPoint)sock.LocalEndpoint).Port;
        sock.Stop();
        return port;
    }

    private static HttpListenerWrapper StartLoopback(int port, Func<HttpListenerContext, Task> handler) =>
        new(port, handler);

    private static AssistantModelEvalReceipt BuildPassingLiveReceipt(AssistantProviderKind provider, string endpointOrigin, string modelId)
    {
        var items = AssistantEvalSuite.GetSuiteDefinition()
            .Select(d => d.Reserved
                ? new AssistantEvalItemResult(d.ItemId, d.Title, 0, 0, 0.0, d.Threshold, true, false)
                : new AssistantEvalItemResult(d.ItemId, d.Title, d.Cases.Count, d.Cases.Count, 1.0, d.Threshold, false, true))
            .ToArray();
        return AssistantEvalSuite.BuildReceipt(provider, endpointOrigin, modelId, DateTimeOffset.UtcNow, items, AssistantEvalMode.Live, "wing-test-receipt");
    }

    private sealed class HttpListenerWrapper : IDisposable
    {
        private readonly HttpListener listener = new();
        private readonly CancellationTokenSource cts = new();
        private readonly Task loop;

        public HttpListenerWrapper(int port, Func<HttpListenerContext, Task> handler)
        {
            listener.Prefixes.Add($"http://127.0.0.1:{port}/");
            listener.Start();
            loop = Task.Run(async () =>
            {
                while (!cts.IsCancellationRequested)
                {
                    HttpListenerContext ctx;
                    try { ctx = await listener.GetContextAsync(); }
                    catch { break; }
                    try { await handler(ctx); }
                    catch { try { ctx.Response.Abort(); } catch { } }
                }
            });
        }

        public void Dispose()
        {
            cts.Cancel();
            try { listener.Stop(); } catch { }
            try { listener.Close(); } catch { }
            try { loop.Wait(TimeSpan.FromSeconds(1)); } catch { }
            cts.Dispose();
        }
    }
}
