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
        Check("WingRecipe_TheTurnedTipsAreTheAgreedOnes", TurnedTipsAreTheAgreedOnes);
        Check("WingRecipe_ACatalogueOutlineTurnsIntoItsTip", CatalogueTurnsIntoTheTip);
        Check("WingRecipe_DeclaredEdgeIsNoPass", DeclaredEdgeIsNoPass);
        Check("WingDesign_ReportModels_DataEChunkRoundTripAndTamperRejection", DataEChunkRoundTripAndTamperRejection);
        Check("WingDesign_ReportModels_LexDSlugSanitizer", LexDSlugSanitizer);
        Check("WingDesign_AssistantWingStrategy_ValidatesGenOnlyLab01Ai03AndForbiddenFields", AssistantWingStrategyValidation);
    }

    /// <summary>The outlines that the human agreed to on 2027-01-02, read off the files of the sheet (mm inboard of the tip, leading edge, trailing edge), on the wings that the sheet shows.</summary>
    private static void TurnedTipsAreTheAgreedOnes()
    {
        var agreed = new Dictionary<PlanformOutline, (double Inboard, double Leading, double Trailing)[]>
        {
            [PlanformOutline.Tapered] = [(0.0000, 49.9028, 62.3600), (1.0316, 45.8600, 66.4096), (3.9853, 42.5361, 69.9281), (15.1134, 40.7916, 72.4065), (29.8514, 39.0305, 75.1396), (59.9100, 35.4388, 80.7140)],
            [PlanformOutline.Elliptical] = [(0.0000, 58.0372, 63.4075), (1.0129, 54.7973, 66.6011), (4.0516, 52.2498, 70.6276), (15.1080, 45.3730, 82.8320), (30.0667, 39.2714, 93.1018), (59.8937, 32.9739, 101.8781)],
            [PlanformOutline.Bell] = [(0.0000, 65.8651, 75.0584), (0.9674, 62.0029, 78.8577), (4.0088, 57.9564, 82.4631), (14.9298, 56.2455, 82.8089), (30.0274, 54.4295, 83.0262), (60.2634, 50.4211, 84.5755)],
            [PlanformOutline.ReflexHighAspect] = [(0.0000, 50.0389, 64.5770), (1.0316, 46.2389, 68.7237), (3.9853, 43.4068, 73.7808), (15.1134, 40.2115, 80.1517), (29.8514, 36.9797, 86.0199), (59.9100, 31.8003, 93.7529)],
            [PlanformOutline.LowSweepHighCamber] = [(0.0000, 43.4165, 53.1158), (1.0316, 40.3544, 56.1372), (3.9853, 38.1799, 60.1781), (15.1134, 32.2945, 72.7787), (29.8514, 27.3656, 82.8545), (59.9100, 22.7603, 90.7384)],
            [PlanformOutline.SweptInflectedSurf] = [(0.0000, 65.2742, 75.2120), (1.0316, 61.1249, 79.3637), (3.9853, 57.9125, 83.0495), (15.1134, 55.2588, 87.3371), (29.8514, 52.2477, 91.9929), (59.9100, 46.2599, 99.8640)],
            [PlanformOutline.StraightMedian] = [(0.0000, 35.4720, 49.7749), (1.0316, 31.3640, 54.0647), (3.9853, 28.2343, 58.8572), (15.1134, 25.4451, 64.5465), (29.8514, 22.9022, 69.9503), (59.9100, 19.2335, 77.7463)],
            [PlanformOutline.MoustacheSurf] = [(0.0000, 65.1527, 76.2933), (1.0316, 62.6174, 78.8256), (3.9853, 61.2100, 80.2644), (15.1134, 57.6269, 84.0052), (29.8514, 54.2944, 87.4452), (59.9100, 49.9490, 91.7692)]
        };
        foreach (var (outline, points) in agreed)
        {
            byte[] drawn = File.ReadAllBytes(Path.Combine(PlacementTests.RepoRoot(), "tests", "CfdWorkbench.Core.Tests", "WingFamily", $"recipe-{outline}.foil"));
            var curves = FoilSource.Parse(drawn).Definition!.Curves;
            double[] Values(string rail) => [.. curves[rail].Points.Select(p => p[1])];
            var (lead, trail) = TipTurn.Edges(outline, [.. curves["leading"].Points.Select(p => p[0])], Values("leading"), Values("trailing"), Placement.TipOf(drawn).HalfSpanMeters, 0).First();
            byte[] turned = FoilSource.PatchCorners(FoilSource.PatchControlValues(drawn,
                [.. lead.Select((v, i) => ("leading", curves["leading"].Ids[i], v)), .. trail.Select((v, i) => ("trailing", curves["trailing"].Ids[i], v))]), new TipCorners(0, 0, true));
            double half = Placement.TipOf(turned).HalfSpanMeters * 1000;
            var placed = Placement.PlacedSections(turned, [.. points.Select(p => 1 - p.Inboard / half)], [0.0, 1.0]);
            for (int i = 0; i < points.Length; i++)
            {
                double off = Math.Max(Math.Abs(placed[i].Upper[0].X * 1000 - points[i].Leading), Math.Abs(placed[i].Upper[^1].X * 1000 - points[i].Trailing));
                // Elliptical stands half a millimetre aft of the sheet, under the width of its line (0.68 mm), so that its mesh holds.
                Equal(true, off < (outline == PlanformOutline.Elliptical ? 0.6 : 0.005), FormattableString.Invariant($"{outline}, {points[i].Inboard} mm inboard: {off:0.0000} mm from the agreed outline"));
            }
        }
    }

    /// <summary>An outline of the catalogue turns into its tip, and the turn takes nothing off its area. The same specification without the turn is the wing of an earlier build.</summary>
    private static void CatalogueTurnsIntoTheTip()
    {
        foreach (var preset in WingfoilOutlineCatalog.All)
        {
            var spec = WingfoilOutlineCatalog.CreateWingSpec(preset);
            byte[] before = MultiSectionRecipeSeeder.EmitFoilDsl(spec).FoilDslBytes, now = WingfoilOutlineCatalog.SeedFromPreset(preset).FoilDslBytes;
            var (old, wing) = (WingEstimates.From(before, "before", 0), WingEstimates.From(now, "now", 0));
            Equal(false, Encoding.UTF8.GetString(before).Contains("corner", StringComparison.Ordinal), preset.Id);
            Equal("round", TipCornerState.Of(now)!.Shape, preset.Id);
            Equal(true, wing.TipChordMeters / wing.RootChordMeters < 0.15 && wing.TipChordMeters < 0.6 * old.TipChordMeters, FormattableString.Invariant($"{preset.Id}: flat end {1000 * wing.TipChordMeters:0.0} mm"));
            Equal(FormattableString.Invariant($"{old.AreaSquareMeters * 1e4:0.0} {old.SpanMeters * 1000:0.0}"), FormattableString.Invariant($"{wing.AreaSquareMeters * 1e4:0.0} {wing.SpanMeters * 1000:0.0}"), preset.Id);
        }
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
