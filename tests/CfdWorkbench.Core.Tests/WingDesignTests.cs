using System.Text;
using System.Text.Json;
using CfdWorkbench.Core;
using CfdWorkbench.Core.Assistant;
using CfdWorkbench.Core.SolverSetup;
using CfdWorkbench.Core.WingDesign;
using static CfdWorkbench.Core.Tests.IdentityTests;

namespace CfdWorkbench.Core.Tests;

internal static class WingDesignTests
{
    internal static void Run()
    {
        Check("WingDesign_Rulebook_HasAll20RulesAndRefusesUnknown", RulebookHasAll20RulesAndRefusesUnknown);
        Check("WingDesign_BriefCompiler_ExactIttc15CAndBoundaryWarnings", BriefCompilerExactIttc15CAndBoundaryWarnings);
        Check("WingDesign_BriefCompiler_UsesTheBriefsOwnWater", BriefCompilerUsesTheBriefsOwnWater);
        Check("WingDesign_BriefCompiler_RefusesInvalidInputs", BriefCompilerRefusesInvalidInputs);
        Check("WingDesign_MultiSectionSeeder_3And4StationAndDeduplicatesProfiles", MultiSectionSeeder3And4StationAndDeduplicates);
        Check("WingDesign_MultiSectionSeeder_ArchAndOutlineVariantsCertify", ArchAndOutlineVariantsCertify);
        Check("WingDesign_MultiSectionSeeder_RefusesLinkMissingStationSubMinTipAndThinTe", MultiSectionSeederRefusesViolations);
        Check("WingDesign_MultiSectionSeeder_ExplicitThinTeOverrideRecordsFlaggedProvenance", ExplicitThinTeOverrideRecordsFlagged);
        Check("WingRecipe_DeclaredEdgeIsNoPass", DeclaredEdgeIsNoPass);
        Check("WingDesign_ReportModels_DataEChunkRoundTripAndTamperRejection", DataEChunkRoundTripAndTamperRejection);
        Check("WingDesign_ReportModels_LexDSlugSanitizer", LexDSlugSanitizer);
        Check("WingDesign_AssistantWingStrategy_ValidatesGenOnlyLab01Ai03AndForbiddenFields", AssistantWingStrategyValidation);
    }

    private static void RulebookHasAll20RulesAndRefusesUnknown()
    {
        Equal("k3d-wing/1", DesignPrincipleRulebook.RulebookVersion);
        // Ruling 434 D2: the arch of the recipes droops, and no shown text calls it a gull.
        foreach (string shown in DesignPrincipleRulebook.GetAll().SelectMany(p => new[] { p.Title, p.Rationale }).Concat(WingfoilOutlineCatalog.All.SelectMany(o => new[] { o.DisplayName, o.Description })).Append(WingReportModels.ArchName(ArchFamily.Gull)))
            Equal(false, shown.Contains("gull", StringComparison.OrdinalIgnoreCase), shown);
        var all = DesignPrincipleRulebook.GetAll();
        Equal(20, all.Count);
        Equal(9, DesignPrincipleRulebook.ByCategory("SEC").Count);
        Equal(4, DesignPrincipleRulebook.ByCategory("PLAN").Count);
        Equal(3, DesignPrincipleRulebook.ByCategory("ARCH").Count);
        Equal(3, DesignPrincipleRulebook.ByCategory("TWIST").Count);
        Equal(1, DesignPrincipleRulebook.ByCategory("MFG").Count);

        string[] expectedIds =
        [
            "K3D-SEC-01", "K3D-SEC-02", "K3D-SEC-03", "K3D-SEC-04", "K3D-SEC-05",
            "K3D-SEC-06", "K3D-SEC-07", "K3D-SEC-08", "K3D-SEC-09",
            "K3D-PLAN-01", "K3D-PLAN-02", "K3D-PLAN-03", "K3D-PLAN-04",
            "K3D-ARCH-01", "K3D-ARCH-02", "K3D-ARCH-03",
            "K3D-TWIST-01", "K3D-TWIST-02", "K3D-TWIST-03",
            "K3D-MFG-01"
        ];
        foreach (string id in expectedIds)
        {
            var rule = DesignPrincipleRulebook.RequireKnown(id);
            Equal(id, rule.RuleId);
            Equal(true, !string.IsNullOrWhiteSpace(rule.Title));
            Equal(true, !string.IsNullOrWhiteSpace(rule.Rationale));
            Equal(true, !string.IsNullOrWhiteSpace(rule.SourceRef));
            Equal(true, Lab01CopyLint.CheckText(rule.Title).Passed);
            Equal(true, Lab01CopyLint.CheckText(rule.Rationale).Passed);
        }

        Refuses("WING-RULE-UNKNOWN", () => DesignPrincipleRulebook.RequireKnown("K3D-FAKE-99"));
        Refuses("WING-RULE-UNKNOWN", () => DesignPrincipleRulebook.ValidateCitations(["K3D-SEC-01", "K3D-FAKE-99"]));
    }

    private static void BriefCompilerExactIttc15CAndBoundaryWarnings()
    {
        var brief = WingBriefCompiler.Compile(new WingBriefRequest(
            Discipline: "downwind",
            LoadN: 1050.0,
            MassKg: null,
            KitKg: null,
            SpeedsKn: [9.5, 14.0, 19.5],
            DepthM: 0.45,
            MaxSpanM: 1.10,
            TargetAreaM2: 0.106,
            FuselageMm: 640.0));

        Equal(1, brief.SchemaVersion);
        Equal(WingReportModels.BriefArtifactKind, brief.ArtifactKind);
        Equal(true, brief.InsideAdmittedReBracket);
        Equal(0, brief.Warnings.Count);
        Equal(3, brief.OperatingTargets.Count);

        var water = DisciplinePresets.DefaultSaltWater15C;
        double deltaP = DisciplinePresets.StandardAtmospherePa + water.Rho * 9.80665 * 0.45 - water.Pv;

        for (int i = 0; i < 3; i++)
        {
            var t = brief.OperatingTargets[i];
            double v = t.SpeedKn * DisciplinePresets.KnotsToMps;
            double q = 0.5 * water.Rho * v * v;
            double sigma = deltaP / q;
            double clReq = 1050.0 / (q * 0.106);
            double reRoot = v * brief.EstimatedRootChordM / water.Nu;
            double reTip = v * brief.EstimatedTipChordM / water.Nu;

            Equal(true, Math.Abs(t.DynamicPressurePa - q) / q < 1e-12);
            Equal(true, Math.Abs(t.CavitationNumberSigma - sigma) / sigma < 1e-12);
            Equal(true, Math.Abs(t.RequiredCl - clReq) / clReq < 1e-12);
            Equal(true, Math.Abs(t.EstimatedReRoot - reRoot) / reRoot < 1e-12);
            Equal(true, Math.Abs(t.EstimatedReTip - reTip) / reTip < 1e-12);
            Equal(true, t.InsideAdmittedReBracket);
        }

        // Companion 22.0 kn over-ceiling check -> exit 0 in CLI with ReAboveAdmittedMax warning
        var highSpeed = WingBriefCompiler.Compile(new WingBriefRequest(
            Discipline: "downwind",
            LoadN: 1050.0,
            MassKg: null,
            KitKg: null,
            SpeedsKn: [9.5, 14.0, 22.0],
            DepthM: 0.45,
            MaxSpanM: 1.10,
            TargetAreaM2: 0.106,
            FuselageMm: 640.0));
        Equal(false, highSpeed.InsideAdmittedReBracket);
        Equal(false, highSpeed.OperatingTargets[2].InsideAdmittedReBracket);
        Equal(true, highSpeed.Warnings.Any(w => w.Code == "ReAboveAdmittedMax"));

        // Mass + kit conversion (~1050 N) and omitted fuselage ("not applied")
        var massBrief = WingBriefCompiler.Compile(new WingBriefRequest(
            Discipline: "downwind",
            LoadN: null,
            MassKg: 90.0,
            KitKg: 17.07,
            SpeedsKn: [9.5, 14.0, 19.5],
            DepthM: 0.45,
            MaxSpanM: 1.10,
            TargetAreaM2: 0.106,
            FuselageMm: null));
        Equal(true, Math.Abs(massBrief.LoadN - 107.07 * 9.80665) < 1e-9);
        Equal("not applied", massBrief.FuselageTrimProvenance);
    }

    private static void BriefCompilerUsesTheBriefsOwnWater()
    {
        // FR-199: IttcWater.csv rows 22 °C and 15 °C at 35.16504 g/kg.
        var request = new WingBriefRequest("downwind", 1050.0, null, null, [9.5, 14.0, 19.5], DepthM: 0.45, MaxSpanM: 1.10, TargetAreaM2: 0.106);
        var water22 = new WaterRecord(22.0, 35.16504, 1024.2656, 1.0027e-6, 2591.2, DisciplinePresets.IttcSource, DisciplinePresets.IttcTableHash);
        var cold = WingBriefCompiler.Compile(request);

        // The default brief keeps the hash and the request JSON it had before the field existed.
        Equal("280f1980033f90d747cce35e406d78077c98ad2be3d2b16b3dc1b8f2e810564c", cold.BriefBlake3);
        Equal(1670.9, cold.Water.Pv);
        Equal(false, System.Text.Json.JsonSerializer.Serialize(request).Contains("Water", StringComparison.Ordinal));

        var warm = WingBriefCompiler.Compile(request with { Water = water22 });
        Equal(2591.2, warm.Water.Pv);
        double v = 19.5 * 0.514444;
        double sigma = (101325.0 + 1024.2656 * 9.80665 * 0.45 - 2591.2) / (0.5 * 1024.2656 * v * v);
        Equal(true, Math.Abs(warm.OperatingTargets[2].CavitationNumberSigma - sigma) / sigma < 1e-12);
        Equal(true, Math.Abs(warm.OperatingTargets[2].EstimatedReRoot - v * warm.EstimatedRootChordM / 1.0027e-6) < 1e-6);

        // Other water is another brief; the default stated explicitly is the same brief.
        Equal(cold.BriefBlake3, WingBriefCompiler.Compile(request with { Water = DisciplinePresets.DefaultSaltWater15C }).BriefBlake3);
        Equal(false, cold.BriefBlake3 == warm.BriefBlake3);

        foreach (var bad in new[] { water22 with { Pv = double.NaN }, water22 with { Rho = 0 }, water22 with { TableHash = "other" } })
        {
            string code = "(none)";
            try { WingBriefCompiler.Compile(request with { Water = bad }); }
            catch (ContractError e) { code = e.Code; }
            Equal("WING-BRIEF-INVALID", code);
        }
    }

    private static void BriefCompilerRefusesInvalidInputs()
    {
        Refuses("WING-BRIEF-INVALID", () => WingBriefCompiler.Compile(new WingBriefRequest(
            "downwind", 1050, null, null, [18.0, 12.0], 0.45, 1.10, 0.106)));
        Refuses("WING-BRIEF-INVALID", () => WingBriefCompiler.Compile(new WingBriefRequest(
            "downwind", 1050, null, null, [9.5, 14.0], 0.0, 1.10, 0.106)));
        Refuses("WING-BRIEF-INVALID", () => WingBriefCompiler.Compile(new WingBriefRequest(
            "downwind", -10, null, null, [9.5, 14.0], 0.45, 1.10, 0.106)));
        Refuses("WING-BRIEF-INVALID", () => WingBriefCompiler.Compile(new WingBriefRequest(
            "unknown-sport", 1050, null, null, [9.5, 14.0], 0.45, 1.10, 0.106)));
        Refuses("WING-BRIEF-INVALID", () => WingBriefCompiler.Compile(new WingBriefRequest(
            "downwind", 1050, 90, null, [9.5, 14.0], 0.45, 1.10, 0.106)));
        Refuses("WING-MFG-TE-FLOOR", () => WingBriefCompiler.Compile(new WingBriefRequest(
            "downwind", 1050, null, null, [9.5, 14.0], 0.45, 1.10, 0.106, TeFloorMm: 0.25)));
    }

    private static void MultiSectionSeeder3And4StationAndDeduplicates()
    {
        var spec3 = new MultiSectionWingSpec(
            WingName: "Bell Gull Glide",
            SpanMeters: 1.10,
            RootChordMeters: 0.115,
            TipChordMeters: 0.040,
            PlanformOutline: PlanformOutline.Bell,
            ArchFamily: ArchFamily.Gull,
            ArchAngleDeg: -4.5,
            SweepQuarterChordDeg: 4.0,
            WashoutDeg: -1.8,
            Stations:
            [
                new("root", 0.0, "cfdw-glide-root-115", 0.115),
                new("55%", 0.55, "cfdw-dw-092", 0.094),
                new("tip", 1.0, "cfdw-tip-ramp-084", 0.084)
            ],
            TeThicknessMm: 0.50);

        var result1 = MultiSectionRecipeSeeder.EmitFoilDsl(spec3);
        var result2 = MultiSectionRecipeSeeder.EmitFoilDsl(spec3);
        Equal(true, result1.FoilDslBytes.AsSpan().SequenceEqual(result2.FoilDslBytes));
        Equal(result1.SourceBlake3, result2.SourceBlake3);
        Equal(result1.SurfaceHash, result2.SurfaceHash);
        Equal(true, result1.ManufacturingCheck.MeetsTeFloor);
        Equal(true, result1.ManufacturingCheck.RootSparZoneOk);

        string dslText = Encoding.UTF8.GetString(result1.FoilDslBytes);
        Equal(true, dslText.Contains("foildsl \"4.3\"", StringComparison.Ordinal));
        Equal(true, dslText.Contains("at root profile \"cfdw-glide-root-115\"", StringComparison.Ordinal));
        Equal(true, dslText.Contains("at 55% profile \"cfdw-dw-092\"", StringComparison.Ordinal));
        Equal(true, dslText.Contains("at tip profile \"cfdw-tip-ramp-084\"", StringComparison.Ordinal));

        var parsed = FoilSource.Parse(result1.FoilDslBytes);
        Equal(true, parsed.IsParsed);
        Equal(GeometryStatus.Certified, Geometry.Assess(parsed).Status);

        // Deduplicated profiles {} when two stations share one profile id, plus 4-station override
        var spec4Shared = spec3 with
        {
            Stations =
            [
                new("root", 0.0, "cfdw-glide-root-115", 0.115),
                new("25%", 0.25, "cfdw-dw-092", 0.100),
                new("65%", 0.65, "cfdw-dw-092", 0.090),
                new("tip", 1.0, "cfdw-tip-ramp-084", 0.084)
            ]
        };
        var res4 = MultiSectionRecipeSeeder.EmitFoilDsl(spec4Shared);
        string text4 = Encoding.UTF8.GetString(res4.FoilDslBytes);
        int occurrences = text4.Split("profile \"cfdw-dw-092\" {", StringSplitOptions.None).Length - 1;
        Equal(1, occurrences);
        Equal(true, text4.Contains("at 25% profile \"cfdw-dw-092\"", StringComparison.Ordinal));
        Equal(true, text4.Contains("at 65% profile \"cfdw-dw-092\"", StringComparison.Ordinal));
        var parsed4 = FoilSource.Parse(res4.FoilDslBytes);
        Equal(true, parsed4.IsParsed);
        Equal(GeometryStatus.Certified, Geometry.Assess(parsed4).Status);
    }

    private static void ArchAndOutlineVariantsCertify()
    {
        foreach (var arch in Enum.GetValues<ArchFamily>())
        foreach (var outline in Enum.GetValues<PlanformOutline>())
        {
            var spec = new MultiSectionWingSpec(
                WingName: $"Variant {arch} {outline}",
                SpanMeters: 1.05,
                RootChordMeters: 0.120,
                TipChordMeters: 0.042,
                PlanformOutline: outline,
                ArchFamily: arch,
                ArchAngleDeg: arch == ArchFamily.Dihedral ? 3.5 : -4.0,
                SweepQuarterChordDeg: 3.0,
                WashoutDeg: -1.5,
                Stations:
                [
                    new("root", 0.0, "cfdw-glide-root-115", 0.115),
                    new("55%", 0.55, "cfdw-dw-092", 0.094),
                    new("tip", 1.0, "cfdw-speed-082", 0.082)
                ],
                TeThicknessMm: 0.50);
            var seeded = MultiSectionRecipeSeeder.EmitFoilDsl(spec);
            var parsed = FoilSource.Parse(seeded.FoilDslBytes);
            Equal(true, parsed.IsParsed);
            Equal(GeometryStatus.Certified, Geometry.Assess(parsed).Status);
        }
    }

    private static void MultiSectionSeederRefusesViolations()
    {
        var baseSpec = new MultiSectionWingSpec(
            WingName: "Test Wing",
            SpanMeters: 1.10,
            RootChordMeters: 0.115,
            TipChordMeters: 0.040,
            PlanformOutline: PlanformOutline.Tapered,
            ArchFamily: ArchFamily.Flat,
            ArchAngleDeg: 0.0,
            SweepQuarterChordDeg: 2.0,
            WashoutDeg: -1.0,
            Stations:
            [
                new("root", 0.0, "cfdw-glide-root-115", 0.115),
                new("55%", 0.55, "cfdw-dw-092", 0.094),
                new("tip", 1.0, "cfdw-tip-ramp-084", 0.084)
            ],
            TeThicknessMm: 0.50);

        // Missing root or tip
        Refuses("WING-STATION-INVALID", () => MultiSectionRecipeSeeder.EmitFoilDsl(baseSpec with
        {
            Stations = [new("25%", 0.25, "cfdw-dw-092", 0.095), new("tip", 1.0, "cfdw-tip-ramp-084", 0.084)]
        }));
        Refuses("WING-STATION-INVALID", () => MultiSectionRecipeSeeder.EmitFoilDsl(baseSpec with
        {
            Stations = [new("root", 0.0, "cfdw-glide-root-115", 0.115), new("55%", 0.55, "cfdw-dw-092", 0.094)]
        }));

        // LINK profile forbidden
        Refuses("WING-CATALOG-LINK-FORBIDDEN", () => MultiSectionRecipeSeeder.EmitFoilDsl(baseSpec with
        {
            Stations =
            [
                new("root", 0.0, "cfdw-glide-root-115", 0.115),
                new("55%", 0.55, "speer-h105", 0.094),
                new("tip", 1.0, "cfdw-tip-ramp-084", 0.084)
            ]
        }));

        // Sub-minimum tip chord
        Refuses("DSL-TIP-CHORD-MIN", () => MultiSectionRecipeSeeder.EmitFoilDsl(baseSpec with
        {
            RootChordMeters = 0.200,
            TipChordMeters = 0.003
        }));

        // Thin TE without override
        Refuses("WING-MFG-TE-FLOOR", () => MultiSectionRecipeSeeder.EmitFoilDsl(baseSpec with
        {
            TeThicknessMm = 0.20
        }));
    }

    private static void ExplicitThinTeOverrideRecordsFlagged()
    {
        var spec = new MultiSectionWingSpec(
            WingName: "Thin TE Race",
            SpanMeters: 1.00,
            RootChordMeters: 0.110,
            TipChordMeters: 0.038,
            PlanformOutline: PlanformOutline.Tapered,
            ArchFamily: ArchFamily.Flat,
            ArchAngleDeg: 0.0,
            SweepQuarterChordDeg: 4.0,
            WashoutDeg: -1.0,
            Stations:
            [
                new("root", 0.0, "cfdw-glide-root-115", 0.110),
                new("55%", 0.55, "cfdw-speed-082", 0.082),
                new("tip", 1.0, "cfdw-tip-ramp-084", 0.080)
            ],
            TeThicknessMm: 0.20,
            AllowThinTeOverride: true,
            ThinTeOverrideReason: "CNC race prototype");

        var seeded = MultiSectionRecipeSeeder.EmitFoilDsl(spec);
        Equal("Flagged", seeded.ManufacturingProvenance);
        Equal(false, seeded.ManufacturingCheck.MeetsTeFloor);
    }

    /// <summary>The recipe repeats the thickness that was asked for. Nothing measures the edge of the emitted wing there.</summary>
    private static void DeclaredEdgeIsNoPass()
    {
        foreach (double mm in new[] { 0.40, 0.50, 2.0 })
        {
            var seeded = MultiSectionRecipeSeeder.EmitFoilDsl(new MultiSectionWingSpec(
                WingName: "Declared Edge", SpanMeters: 0.900, RootChordMeters: 0.115, TipChordMeters: 0.040, PlanformOutline: PlanformOutline.StraightMedian,
                ArchFamily: ArchFamily.Flat, ArchAngleDeg: 0.0, SweepQuarterChordDeg: 4.0, WashoutDeg: -1.0,
                Stations: [new("root", 0.0, "cfdw-glide-root-115", 0.110), new("55%", 0.55, "cfdw-speed-082", 0.082), new("tip", 1.0, "cfdw-tip-ramp-084", 0.080)],
                TeThicknessMm: mm));
            Equal("Declared, not measured", seeded.ManufacturingProvenance);
        }
    }

    private static void DataEChunkRoundTripAndTamperRejection()
    {
        var spec = new MultiSectionWingSpec(
            WingName: "Chunk Check",
            SpanMeters: 1.10,
            RootChordMeters: 0.115,
            TipChordMeters: 0.040,
            PlanformOutline: PlanformOutline.Elliptical,
            ArchFamily: ArchFamily.Anhedral,
            ArchAngleDeg: -3.5,
            SweepQuarterChordDeg: 3.0,
            WashoutDeg: -1.2,
            Stations:
            [
                new("root", 0.0, "cfdw-glide-root-115", 0.115),
                new("55%", 0.55, "cfdw-dw-092", 0.094),
                new("tip", 1.0, "cfdw-tip-ramp-084", 0.084)
            ]);
        var seeded = MultiSectionRecipeSeeder.EmitFoilDsl(spec);
        var chunks = WingReportModels.ChunkBytes(seeded.FoilDslBytes);
        Equal(true, chunks.Count > 1);
        Equal(true, chunks.All(c => c.Length <= WingReportModels.FoilDslChunkMaxChars));

        var (decoded, parsed) = WingReportModels.VerifyAndDecodeFoilDsl(chunks, seeded.SourceBlake3, seeded.SurfaceHash);
        Equal(true, decoded.AsSpan().SequenceEqual(seeded.FoilDslBytes));
        Equal(seeded.SurfaceHash, parsed.SurfaceHash);

        Refuses("WING-ARTIFACT-TAMPERED", () =>
            WingReportModels.VerifyAndDecodeFoilDsl(chunks, new string('0', 64), seeded.SurfaceHash));
        Refuses("WING-ARTIFACT-TAMPERED", () =>
            WingReportModels.VerifyAndDecodeFoilDsl(chunks, seeded.SourceBlake3, new string('0', 64)));
    }

    private static void LexDSlugSanitizer()
    {
        Equal("bell-gull-glide", WingReportModels.SanitizeSlug("Bell Gull Glide!"));
        Equal("etc-passwd", WingReportModels.SanitizeSlug("../../../etc/passwd"));
        Equal("wing-candidate", WingReportModels.SanitizeSlug("///...---"));
        Equal(true, WingReportModels.IsValidSlug(WingReportModels.SanitizeSlug("A very long candidate title with LOTS of words 1234567890 extra")));
        Equal(false, WingReportModels.IsValidSlug("../bad"));
        Equal(false, WingReportModels.IsValidSlug("UpperCase"));
        Equal(true, WingReportModels.IsValidSlug("a"));
    }

    private static void AssistantWingStrategyValidation()
    {
        var input = new AssistantValidationInput(
            AssistantArea.Setup,
            AssistantProposalKind.WingStrategy,
            SharedContextText: "Downwind glide 9.5 to 19.5 kn, load 1050 N, depth 0.45 m.");

        string valid = """
            {
              "kind": "wing-strategy",
              "archetypeTitle": "Bell Gull Glide",
              "summary": "Three-station downwind gull wing balancing root stiffness, cruise bucket, and tip bubble ramp.",
              "rootProfileId": "cfdw-glide-root-115",
              "midProfileId": "cfdw-dw-092",
              "tipProfileId": "cfdw-tip-ramp-084",
              "planformOutline": "Bell",
              "archFamily": "Gull",
              "archAngleDeg": -4.5,
              "sweepQuarterChordDeg": 4.0,
              "washoutDeg": -1.8,
              "citedRuleIds": ["K3D-SEC-01", "K3D-ARCH-02", "K3D-MFG-01"],
              "provenance": [
                {"fieldName": "rootProfileId", "tag": "Inferred", "valueDisplay": "cfdw-glide-root-115", "reason": "Matches 34% c root spar zone"}
              ]
            }
            """;
        var ok = AssistantValidators.ValidateResponse(valid, input);
        Equal(AssistantVerdict.Shown, ok.Verdict);
        Equal("cfdw-glide-root-115", ok.WingStrategy?.RootProfileId);

        // Forbidden coordinates/forces
        var coords = AssistantValidators.ValidateResponse(
            valid.Replace("\"washoutDeg\": -1.8,", "\"washoutDeg\": -1.8, \"coordinates\": [[0,0]],", StringComparison.Ordinal),
            input);
        Equal(AssistantVerdict.Refused, coords.Verdict);
        Equal("AI-COORDS-FORBIDDEN", coords.Reason);

        // LINK profile refused
        var link = AssistantValidators.ValidateResponse(
            valid.Replace("cfdw-dw-092", "speer-h105", StringComparison.Ordinal),
            input);
        Equal(AssistantVerdict.Refused, link.Verdict);
        Equal("WING-CATALOG-LINK-FORBIDDEN", link.Reason);

        // Ungrounded numeral in summary (AI-03)
        var ai03 = AssistantValidators.ValidateResponse(
            valid.Replace("Three-station", "Three-station 42.5 kn", StringComparison.Ordinal),
            input);
        Equal(AssistantVerdict.Withheld, ai03.Verdict);

        // LAB-01 forbidden claim
        var lab01 = AssistantValidators.ValidateResponse(
            valid.Replace("Three-station", "Cavitation-free three-station", StringComparison.Ordinal),
            input);
        Equal(AssistantVerdict.Withheld, lab01.Verdict);
    }
}
