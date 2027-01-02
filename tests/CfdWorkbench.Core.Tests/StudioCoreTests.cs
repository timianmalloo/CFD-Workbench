using System.Text;
using System.Text.RegularExpressions;
using CfdWorkbench.Core;
using CfdWorkbench.Core.Assistant;
using CfdWorkbench.Core.CfdRun;
using CfdWorkbench.Core.Explain;
using CfdWorkbench.Core.Studio;
using static CfdWorkbench.Core.Tests.IdentityTests;

namespace CfdWorkbench.Core.Tests;

/// <summary>
/// Wave 1 (`w1a-studio-core`) pure zero-I/O verification suite for <c>CfdWorkbench.Core.Studio</c>:
/// <list type="bullet">
///   <item><c>FoilReq 2.0</c> EBNF parse/round-trip, mandatory <c>StiffnessBlock</c> sizing-only scope (ADR-0017), and cavitation/stiffness tension detection.</item>
///   <item><c>SimReq 1.0</c> EBNF parse/round-trip and refusals;</item>
///   <item>Deterministic slash commands &amp; <c>StudioEditExecutor</c> over <c>AuthoringSession</c> including feasible-bound repair on refusal and 1-step Undo.</item>
///   <item><c>StudioProofLedger</c> (<c>P1..P5</c> staleness derivation from <c>SurfaceHash</c>) and <c>StudioNarrativeBuilder</c> 3-part narrative with explicit <c>LAB-01</c> &amp; <c>FR-020</c> assertions.</item>
///   <item><c>Envelope.Studio</c> <c>RunRecord.Format(..., hasStudio)</c>, <c>&lt;= 1,024 B</c> chunking, <c>NativeProject.Read</c> / <c>Reopen</c> round-trip, and tamper refusal.</item>
/// </list>
/// </summary>
internal static class StudioCoreTests
{
    private static readonly Regex Lab01BannedRegex = new(
        @"(?i)(?<![A-Za-z0-9-])(?:optimized|best|recommended|validated|certified|cavitation-free|ventilation-safe)(?![A-Za-z0-9-])",
        RegexOptions.CultureInvariant);

    private static readonly Regex Fr020InternalIdRegex = new(
        @"\b[A-Z]{2,}-\d[A-Za-z0-9-]*",
        RegexOptions.CultureInvariant);

    private const string SampleFoilReq2 = """
        foilreq "2.0" {
          brief {
            discipline: wingfoil-surf;
            skill: advanced;
          }
          rider {
            mass: 90 kg @stated;
          }
          water {
            kind: salt @defaulted;
            temp: 15 C @defaulted;
            depth_ref: 0.45 m @stated;
          }
          envelope {
            max_span: <= 950 mm hard @stated;
            target_area: ~ 830 cm2 soft(0.8) @stated;
            target_ar: ~ 10.2 soft(0.85) @stated;
            root_tc: ~ 11.2 % soft(0.7) @stated;
          }
          stiffness {
            construction: monolithic_spar @stated;
            laminate: ud-sm-carbon-135 @stated;
            fiber_bias_deg: 10 deg @stated;
            max_tip_deflection: <= 2.0 % hard @stated;
            max_tip_twist: <= 1.5 deg soft(0.8) @stated;
            load_factor: 1.0 @stated;
            scope: "sizing-only-not-structural-signoff";
          }
          objectives {
            takeoff_speed: <= 10.8 kn high @stated;
            cavitation_ceiling: >= 25 kn hard @stated;
            glide_ld: high @stated;
          }
        }
        """;

    private const string ThinWovenFoilReq2 = """
        foilreq "2.0" {
          brief {
            discipline: wingfoil-surf;
            skill: advanced;
          }
          rider {
            mass: 90 kg @stated;
          }
          water {
            kind: salt @defaulted;
            temp: 15 C @defaulted;
            depth_ref: 0.45 m @stated;
          }
          envelope {
            max_span: <= 920 mm hard @stated;
            target_area: ~ 830 cm2 soft(0.8) @stated;
            target_ar: ~ 10.2 soft(0.85) @stated;
            root_tc: ~ 8.5 % soft(0.7) @stated;
          }
          stiffness {
            construction: monolithic_spar @stated;
            laminate: woven-carbon-70 @stated;
            fiber_bias_deg: 0 deg @stated;
            max_tip_deflection: <= 2.0 % hard @stated;
            load_factor: 1.0 @stated;
            scope: "sizing-only-not-structural-signoff";
          }
          objectives {
            takeoff_speed: <= 10.8 kn high @stated;
            cavitation_ceiling: >= 25 kn hard @stated;
          }
        }
        """;

    internal static void Run()
    {
        Check("CustomFormat_NoNonzeroDecimalDigitInSource", TestCustomFormat);
        Check("Studio_Wave6SurfBrief", TestSurfBrief);
        Check("Studio_MauiBriefAndArch", TestMauiBriefAndArch);
        Check("Studio_FoilReq2_ParseFormatRoundTripAndHash", TestFoilReq2RoundTrip);
        Check("Studio_FoilReq2_StiffnessScopeAndTensionDetection", TestFoilReq2StiffnessValidation);
        Check("Studio_SimReq1_ParseRoundTripAndRefusals", TestSimReqParse);
        Check("Studio_SlashCommands_ExecuteRefusalRepairAndUndo", TestSlashCommandsAndExecutor);
        Check("Studio_SlashBatch_SplitContinueCommentsAndPlainBrief", TestSlashBatchSplitAndParse);
        Check("Studio_TerminalHistory_LineAwareNavigationDraftAndEscStash", TestTerminalHistory);
        Check("Studio_ProofLedger_StalenessDerivedFromSurfaceHash", TestProofLedgerStaleness);
        Check("Studio_ProofLedger_CertifiedGeometryWithoutASizedP2Fact_IsNotMet", TestProofLedgerP2NeedsSizing);
        Check("Studio_Narrative_ThreePartAndLab01Fr020Clean", TestNarrativeAndCopyClean);
        Check("Studio_Envelope_FormatChunkingReopenAndTamperRefusal", TestEnvelopeStudioRoundTrip);
        Check("Studio_SeedMaxSpan_EnforcesStatedUpperBoundAcrossPresets", TestSeedMaxSpanEnforcement);
        Check("Studio_BriefExtractor_PlainEnglishDisciplinesConstraintsAndSeedCommand", TestBriefExtractorAndSeedCompiler);
        Check("Studio_Fr360_OfflinePresetCarriesReadTargetsAndNamesUnused", TestFr360OfflinePresetTargets);
        Check("Studio_Fr360_RootChordTargetMetOrNamedMissed", TestFr360RootChordTargetMetOrNamedMissed);
        Check("Studio_SlashEdit_PlanformParityDualRailDeltaAndFlagValidation", TestSlashEditPlanformParityAndSiblings);
        Check("Studio_BriefExtractor_OpenWingGuardComparatorsAndRanges", TestBriefExtractorComparatorsRangesAndOpenWingGuard);
        Check("Studio_BriefExtractor_AWishForStiffnessIsNoNumber", TestStiffnessWish);
        Check("Studio_Narrative_AWingWithoutABriefHasNoTargets", TestDefaultsAreNoTargets);
        Check("Studio_StoredBrief_TheOldDefaultOf28KnotsJudgesNothing", TestStoredBriefOfBefore);
        Check("Studio_EditIntentExtractor_ComparativeGrillingQuantifiedAutoRunAnd4StageOrder", TestEditIntentExtractorAndComparativeGrilling);
        Check("Studio_SetChordDimension_ValidatorSchemaEvalSuiteAnd4StagePlanning", TestSetChordDimensionValidatorSchemaAndPlanning);
        Check("Studio_SlashCommandAst_EveryFieldHasAuthoritativePerturbationCoverage", TestSlashCommandAstAuthoritativePerturbation);
        Check("Studio_SolveWaterFlags_SharedValidationAndUnits", TestSolveWaterFlags);
        Check("Studio_SlashExplain_TopicFocusSectionPlanformStiffnessEmptyDocAndCopyHygiene", TestSlashExplainTopicFocusAndCopyHygiene);
        Check("Studio_CreateWingBriefReset_GeometryEditContractExcludesUnsupportedOps_AndGuidedCompilerNormalizesSectionAndMovableEtas",
            TestCreateWingBriefResetAndGeometryEditSectionParity);
        Check("Studio_SlashWing_ParseBriefStrategizeGoalSeekPromoteHelpAndRefusals", TestSlashWingParsingAndRefusals);
        Check("StudioCore_WingCouncil_OptionsAndStop", TestWingCouncil);
        Check("StudioCore_BriefWords_OutliveTheTurnBound", TestBriefWordsBound);
        Check("Studio_GrillTree_FR131_StiffnessTension_OfferedResolvedFlaggedAndReopened", TestGrillTreeStiffnessTension);
    }

    private static void TestFoilReq2RoundTrip()
    {
        var parsed = FoilReq2Parser.Parse(SampleFoilReq2);
        Must(parsed.IsValid && parsed.Document is not null, parsed.ErrorMessage ?? "FoilReq 2.0 parse failed");
        var doc = parsed.Document!;
        Equal("2.0", doc.Version);
        Must(doc.Stiffness is not null, "StiffnessBlock missing");
        Equal("monolithic_spar", doc.Stiffness!.Construction);
        Equal("ud-sm-carbon-135", doc.Stiffness.Laminate);
        Equal(FoilReq2Document.SizingOnlyScope, doc.Stiffness.Scope);

        string formatted = FoilReq2Serializer.Format(doc);
        var reparsed = FoilReq2Parser.Parse(formatted);
        Must(reparsed.IsValid && reparsed.Document is not null, reparsed.ErrorMessage ?? "Round-trip parse failed");
        Equal(FoilReq2Serializer.ComputeContentHash(doc), FoilReq2Serializer.ComputeContentHash(reparsed.Document!));

        // FoilReq 1.0 remains accepted by FoilReq2Parser.
        var v1 = FoilReq2Parser.Parse("""
            foilreq "1.0" {
              brief { discipline: wingfoil-race; skill: pro; }
              rider { mass: 82 kg @stated; }
              water { kind: salt @defaulted; temp: 15 C @defaulted; depth_ref: 0.5 m @stated; }
            }
            """);
        Must(v1.IsValid && v1.Document is not null && v1.Document.Version == "1.0" && v1.Document.Stiffness is null,
            v1.ErrorMessage ?? "FoilReq 1.0 compatibility failed");
    }

    private static void TestFoilReq2StiffnessValidation()
    {
        // ADR-0017 §Decision 2: StiffnessBlock MUST include scope: "sizing-only-not-structural-signoff";
        string missingScope = SampleFoilReq2.Replace("scope: \"sizing-only-not-structural-signoff\";", "", StringComparison.Ordinal);
        var noScopeRes = FoilReq2Parser.Parse(missingScope);
        Must(!noScopeRes.IsValid, "StiffnessBlock without scope must be refused");

        string wrongScope = SampleFoilReq2.Replace("sizing-only-not-structural-signoff", "structural-certification", StringComparison.Ordinal);
        var wrongScopeRes = FoilReq2Parser.Parse(wrongScope);
        Must(!wrongScopeRes.IsValid, "StiffnessBlock with non-sizing scope must be refused");

        // skin_over_core without skin_thickness must be refused by validator.
        string skinNoThick = SampleFoilReq2.Replace("construction: monolithic_spar @stated;", "construction: skin_over_core @stated;", StringComparison.Ordinal);
        var skinDoc = FoilReq2Parser.Parse(skinNoThick).Document!;
        var skinVal = FoilReq2Validator.Validate(skinDoc);
        Must(skinVal.HasBlockingError, "skin_over_core without skin_thickness must produce blocking error");

        // Physics tension: thin woven-carbon wing at 90 kg rider + 25 kn cavitation ceiling flags STU-STIFFNESS-TENSION.
        var thinDoc = FoilReq2Parser.Parse(ThinWovenFoilReq2).Document!;
        var thinVal = FoilReq2Validator.Validate(thinDoc);
        Must(!thinVal.HasBlockingError, "Physics tension should be a warning, not a syntax/blocking error");
        Must(thinVal.Findings.Any(f => f.Code == FoilReq2Validator.StiffnessTensionCode),
            "Expected STU-STIFFNESS-TENSION finding for 8.5% t/c woven carbon 920 mm wing at 90 kg / 25 kn");
        Must(thinVal.EstimatedTipDeflectionPercentSemispan is > 10.0 and < 11.0,
            $"Expected KB 12 0.0394-based screening deflection near 10.48% semispan, got {thinVal.EstimatedTipDeflectionPercentSemispan}");
        Must(thinVal.CavitationSigmaAtCeiling is > 0.5 and < 2.0, "Expected realistic ITTC cavitation sigma at 25 kn");

        // Ruling 329 D3 single-authority check: FoilReq2 reads StiffnessScope.SizingOnly and StiffnessLaminates directly with zero silent 70 GPa fallback.
        Equal(StiffnessScope.SizingOnly, FoilReq2Document.SizingOnlyScope);
        Equal(StiffnessLaminates.All.Count, FoilReq2Document.AllowedLaminates.Count);
        foreach (var preset in StiffnessLaminates.All)
            Must(FoilReq2Document.AllowedLaminates.Contains(preset.Id), $"Missing laminate '{preset.Id}' in FoilReq2Document.AllowedLaminates");

        string badLaminateDsl = SampleFoilReq2.Replace("ud-sm-carbon-135", "unknown-laminate-999", StringComparison.Ordinal);
        Must(!FoilReq2Parser.Parse(badLaminateDsl).IsValid, "Unknown laminate id must be refused at parse time");

        var forgedUnknownLam = thinDoc with { Stiffness = thinDoc.Stiffness! with { Laminate = "unknown-laminate-999" } };
        var forgedVal = FoilReq2Validator.Validate(forgedUnknownLam);
        Must(forgedVal.HasBlockingError && forgedVal.Findings.Any(f => f.Code == FoilReq2Validator.StiffnessLaminateCode),
            "Unknown laminate id in AST must fail validation with STIFFNESS-LAMINATE");
        Must(forgedVal.EstimatedTipDeflectionPercentSemispan is null,
            "Unknown laminate id must not silently fall back to 70 GPa");

        // No-guessing floor (#36): missing max_span, area/AR, or root_tc must yield null deflection (never fabricate a number).
        var noSpan = thinDoc with { Envelope = thinDoc.Envelope.Where(c => c.Key != "max_span").ToArray() };
        Must(FoilReq2Validator.Validate(noSpan).EstimatedTipDeflectionPercentSemispan is null,
            "Missing max_span must yield null screening deflection");
        var noArea = thinDoc with { Envelope = thinDoc.Envelope.Where(c => c.Key is not ("target_area" or "target_ar")).ToArray() };
        Must(FoilReq2Validator.Validate(noArea).EstimatedTipDeflectionPercentSemispan is null,
            "Missing target_area/target_ar must yield null screening deflection");
        var noTc = thinDoc with { Envelope = thinDoc.Envelope.Where(c => c.Key != "root_tc").ToArray() };
        Must(FoilReq2Validator.Validate(noTc).EstimatedTipDeflectionPercentSemispan is null,
            "Missing root_tc must yield null screening deflection");
    }

    private static void TestSimReqParse()
    {
        using var session = new AuthoringSession();
        session.Seed(new SetupSeedRequest("wingfoil-surf", AcknowledgeAllFlagged: true), Guid.NewGuid().ToString("D"));
        var snap = session.Snapshot();

        string simReqText = $$"""
            simreq "1.0" {
              target {
                revision: r1;
                surface_hash: "{{snap.SurfaceHash}}";
              }
              scenarios {
                point drop_25kn {
                  intent: "25 kn steep wave drop cavitation screen";
                  speed: 25 kn @stated;
                  trim: hold_load(1050 N) @stated;
                  depth_ref: 0.45 m @stated;
                }
                point carve_15kn {
                  intent: "15 kn bottom turn carve";
                  speed: 15 kn @stated;
                  trim: fixed_alpha(4.5 deg) @stated;
                  depth_ref: 0.45 m @stated;
                }
              }
              physics {
                regime: steady_rans_SpalartAllmaras;
                water: ittc_seawater(15 C);
                cavitation_mode: single_phase_cp_screen;
              }
              verification {
                mesher: structured @defaulted;
                density: standard @defaulted;
                yplus_p95_max: 1.0;
                cl_half_band: 0.001;
                cd_half_band: 0.0002;
                max_iterations: 2000;
              }
              execution {
                pressure_arm: cpu_gamg @defaulted;
                in_situ_interval: 500;
                est_wall_minutes: 18;
              }
            }
            """;

        var parsed = SimReqParser.Parse(simReqText);
        Must(parsed.IsValid && parsed.Document is not null, parsed.ErrorMessage ?? "SimReq 1.0 parse failed");
        var doc = parsed.Document!;
        Equal(2, doc.Scenarios.Count);
        Equal(500, doc.Execution.InSituInterval);

        string formatted = SimReqSerializer.Format(doc);
        var reparsed = SimReqParser.Parse(formatted);
        Must(reparsed.IsValid && reparsed.Document is not null, reparsed.ErrorMessage ?? "SimReq round-trip parse failed");
        Equal(SimReqSerializer.ComputeContentHash(doc), SimReqSerializer.ComputeContentHash(reparsed.Document!));

        // Stale surface hash refused.
        var staleCheck = SimReqValidator.Validate(doc, new string('f', 64));
        Must(staleCheck.HasBlockingError && staleCheck.Findings.Any(f => f.Code == SimReqValidator.StaleSurfaceCode),
            "Mismatched surface_hash must trigger STU-SIMREQ-STALE");

        // A setup saved before the wing run's own turbulence model was named still reads; a model no one wrote does not.
        Must(SimReqParser.Parse(simReqText.Replace("steady_rans_SpalartAllmaras", "steady_rans_kOmegaSST", StringComparison.Ordinal)).IsValid, "an older setup still reads");
        Must(!SimReqParser.Parse(simReqText.Replace("steady_rans_SpalartAllmaras", "steady_rans_other", StringComparison.Ordinal)).IsValid, "an unknown regime is refused");

        // 4 scenario points refused by grammar.
        int scenEnd = simReqText.IndexOf("  physics {", StringComparison.Ordinal);
        int closeBrace = simReqText.LastIndexOf('}', scenEnd);
        string badFour = simReqText[..closeBrace] +
            "    point p3 { intent: \"p3\"; speed: 12 kn @stated; trim: fixed_alpha(3 deg) @stated; depth_ref: 0.4 m @stated; }\n" +
            "    point p4 { intent: \"p4\"; speed: 18 kn @stated; trim: fixed_alpha(2 deg) @stated; depth_ref: 0.4 m @stated; }\n" +
            simReqText[closeBrace..];
        Must(!SimReqParser.Parse(badFour).IsValid, "SimReq with 4 scenario points must be refused");
    }

    private const string SurfBrief =
        "Create a wing for wing foiling with the following focus:\r\n" +
        "- Wave riding (waist high to double overhead waves as goal)\r\n" +
        "- 90kg rider (advanced rider)\r\n" +
        "- assume default board is 85L and 22 degree Celsius sea water (maui) - board, wing and additional components weight less than 8kg\r\n" +
        "- wind range 12kts to 25kts\r\n" +
        "- foiling velocity range 8kts to 25kts\r\n" +
        "- optimize for the following\r\n" +
        "  - pitch stability\r\n" +
        "  - low stall speed\r\n" +
        "  - acceleration over top-end velocity\r\n" +
        "  - efficiency and glide over absolute low end\r\n" +
        "  - maneuverability (roll and carve radius for tight radius wave riding and bump linking)\r\n" +
        "  - keep total span under 950mm\r\n" +
        "  - keep AR above 8.5 but no more than 11\r\n" +
        "  - target surface area between 600cm2 and 800 cm2 the smaller the better\r\n" +
        "- take inspiration from the following foils:\r\n" +
        "  - F4 foils Orca \r\n" +
        "  - F-one foils Sk8\r\n" +
        "  - KT Atlas\r\n" +
        "- I want you to focus on an optimized foil section first then the outline\r\n" +
        "  - I am partial to Eppler pressure recovery foil sections - consider a derivative/evolution from that\r\n" +
        "    - must consider range of motion and aoa etc for a wingfoil \r\n" +
        "    - must consider pitch stability \r\n" +
        "    - must optimize for ability to get maximal stiffness (manufacturing constraint.. will imply thickness constraints)\r\n" +
        "    - i care less about pumpability and more about lift, drag, acceleration, control and overall efficiency \r\n" +
        "- I want tapered outline with tip chord less than 25% of root chord\r\n" +
        "    - consider sheered elliptical as a starting point for geometry but then evolve from there\r\n" +
        "    - leading edge should have more rake and curve than the trailing edge\r\n" +
        "    - trailing edge should be straighter than the leading edge\r\n" +
        "    - trailing edge can taper in from root then inflect to be straighter to tip\r\n" +
        "- Tip must be rounded at leading edge, can be rounded at trailing edge as well \r\n" +
        "- I want a \"w\" or \"moustache\" in terms of dihedral start by thinking of an anhedral shape with the tip \"flipped\" up at the optimal distance from tip chord to help minimize ventilation - particularly on large tip breaches\r\n" +
        "\r\n";

    private static void TestSurfBrief()
    {
        var doc = StudioBriefExtractor.ExtractFromPlainText(SurfBrief).Document;
        Must(doc.Rider.Find("mass")?.Quantity.Value == 90 && doc.Rider.Find("foil_mass")?.Quantity.Value == 8,
            "Rider and equipment must be separate.");
        Must(doc.FindConstraint("taper")?.Quantity?.Value == 0.25 &&
            doc.FindConstraint("max_span")?.Quantity?.Value == 950 &&
            doc.FindConstraint("target_area")?.Quantity?.Value == 700 &&
            doc.Envelope.Count(c => c.Key == "target_ar") == 2, "Preserve planform limits.");
        string dsl = FoilReq2Serializer.Format(doc);
        Must(FoilReq2Parser.Parse(dsl).IsValid && !FoilReq2Parser.Parse(dsl.Replace("0.25", "0.25 mm")).IsValid,
            "Only dimensionless taper ratios may round-trip.");
        var goals = StudioBriefExtractor.ExtractFromPlainText(
            "board and foil weigh 8 kg, tip chord 25% of root, takeoff <= 11 kn, cruise 13..17 kn, top speed 22 kn").Document;
        Must(goals.Rider.Find("foil_mass")?.Quantity.Value == 8 && goals.FindConstraint("taper")?.Quantity?.Value == 0.25 &&
            goals.FindObjective("cruise_speed")?.Quantity?.Value == 15 &&
            goals.FindObjective("takeoff_speed")?.Quantity?.Value == 11 && goals.FindObjective("top_speed")?.Quantity?.Value == 22,
            "Separate cruise, takeoff and top speed.");
    }

    /// <summary>"Maximal stiffness" is a wish. The 1.5 % is Workbench's own reading: it is shown as that, and it judges no wing.</summary>
    private static void TestStiffnessWish()
    {
        foreach (string words in new[] { "90 kg rider, 10 to 20 kn, must optimize for maximal stiffness", "90 kg rider, 10 to 20 kn, high-modulus carbon", "90 kg rider, 10 to 20 kn, for jumping high" })
        {
            var doc = StudioBriefExtractor.ExtractFromPlainText(words).Document;
            var goal = doc.Stiffness?.MaxTipDeflection ?? throw new InvalidOperationException(words + ": no value for the wish");
            Must(goal is { Tag.Kind: "@inferred", Quantity.Value: 1.5 }, $"{words}: {goal.Quantity?.Format()} {goal.Tag.Kind}");
            foreach (double percent in new[] { 0.8, 3.0 })
            {
                var row = StudioNarrativeBuilder.BuildNarrative(new StudioNarrativeInput(doc, "r1", 0.88, 0.08, 9.7, TipDeflectionPercentSemispan1g: percent))
                    .GoalEvaluations.Single(r => r.GoalName == "Bending and twist stiffness");
                Must(row.Status == "Computed" && row.TargetDisplay == "1.5 % of the half span, Workbench's own value for your wish", $"{words}, {percent} %: {row.Status}, {row.TargetDisplay}");
            }
        }
        // A limit that the person did state stands, and a later wish does not write over it.
        const string dsl = "foilreq \"2.0\" { brief { discipline: surffoil; skill: advanced; } rider { mass: 90 kg @stated; } water { kind: salt @stated; temp: 22 C @stated; } stiffness { construction: skin_over_core @stated; laminate: ud-hm-carbon-175 @stated; max_tip_deflection: <= 1.0 % hard @stated; scope: \"sizing-only-not-structural-signoff\"; } }";
        var stated = FoilReq2Parser.Parse(dsl).Document ?? throw new InvalidOperationException("the brief of the check does not parse: " + FoilReq2Parser.Parse(dsl).ErrorMessage);
        var kept = StudioBriefExtractor.ExtractFromPlainText("as stiff as possible", stated).Document.Stiffness!.MaxTipDeflection!;
        Must(kept is { Tag.Kind: "@stated", Quantity.Value: 1.0 }, $"a stated 1.0 % became {kept.Quantity?.Format()} {kept.Tag.Kind}");
        Must(StudioNarrativeBuilder.BuildNarrative(new StudioNarrativeInput(stated, "r1", 0.88, 0.08, 9.7, TipDeflectionPercentSemispan1g: 1.4)).GoalEvaluations.Single(r => r.GoalName == "Bending and twist stiffness").Status == "Gap", "a stated limit judges");
    }

    /// <summary>A wing that was opened without a brief has the defaults of the program in its document. None of them is a target of the person.</summary>
    private static void TestDefaultsAreNoTargets()
    {
        const string dsl = "foilreq \"2.0\" { brief { discipline: wingfoil-race; skill: advanced; } rider { mass: 85 kg TAG; } water { kind: salt TAG; temp: 15 C TAG; } envelope { max_span: <= 1050 mm soft(0.8) TAG; } stiffness { construction: skin_over_core TAG; laminate: ud-hm-carbon-175 TAG; max_tip_deflection: <= 2.0 % soft(0.8) TAG; scope: \"sizing-only-not-structural-signoff\"; } objectives { cavitation_ceiling: >= 28 kn high TAG; takeoff_speed: <= 10 kn medium TAG; } }";
        StudioAssessmentNarrative Of(string tag)
        {
            var parsed = FoilReq2Parser.Parse(dsl.Replace("TAG", tag, StringComparison.Ordinal));
            return StudioNarrativeBuilder.BuildNarrative(new StudioNarrativeInput(parsed.Document ?? throw new InvalidOperationException(parsed.ErrorMessage), "r1", 0.88, 0.08, 9.7,
                LocalGlideLd: 20, LocalVCritKnots: 24, LocalTakeoffKnots: 12, TipDeflectionPercentSemispan1g: 2.4));
        }
        foreach (string tag in new[] { "@defaulted", "@inferred" })
        {
            var none = Of(tag);
            Must(none.GoalEvaluations.All(r => r.Status is "Computed" or "Pending"), tag + ": " + string.Join(" / ", none.GoalEvaluations.Select(r => r.GoalName + " " + r.TargetDisplay + " " + r.Status)));
            Must(!none.DesignIntentRecap.Contains("Design target", StringComparison.Ordinal) && !none.DesignIntentRecap.Contains("85 kg", StringComparison.Ordinal) && !none.DesignIntentRecap.Contains("1050", StringComparison.Ordinal) && none.DesignIntentRecap.Contains("spans 880 mm", StringComparison.Ordinal), tag + ": " + none.DesignIntentRecap);
            Must(!none.FullPlainText.Contains("28 kn", StringComparison.Ordinal) && !none.FullPlainText.Contains("28.0", StringComparison.Ordinal), none.FullPlainText);
        }
        var stated = Of("@stated");
        Must(stated.GoalEvaluations.Count(r => r.Status == "Gap") == 3, string.Join(" / ", stated.GoalEvaluations.Select(r => r.GoalName + " " + r.Status)));
        Must(stated.DesignIntentRecap == "Design target: wingfoil-race hydrofoil (advanced rider), rider mass 85 kg, span <= 1050 mm, cavitation target >= 28 kn, ud-hm-carbon-175 skin over core, bending <= 2 %.", stated.DesignIntentRecap);
    }

    /// <summary>The Studio's own brief once held 28 kn as stated by the person. In a project from then it judges nothing; a later 28 kn is the person's.</summary>
    private static void TestStoredBriefOfBefore()
    {
        var doc = FoilReq2Parser.Parse("foilreq \"2.0\" { brief { discipline: wingfoil-race; skill: advanced; } rider { mass: 85 kg @defaulted; } water { kind: salt @defaulted; temp: 15 C @defaulted; } objectives { cavitation_ceiling: >= 28 kn high @stated; takeoff_speed: <= 9 kn medium @stated; } }").Document!;
        FoilReq2Document Read(FoilReq2Document stored, DateTimeOffset at) => StoredBrief.Latest(StudioRecords.FinalizeSession(new StudioSessionRecord(Guid.NewGuid().ToString("D"), "s", at,
            [StudioRecords.CreateFoilReqVersion(stored, "v1", createdUtc: at)], [], [], [], "")))!;
        var before = new DateTimeOffset(2026, 12, 20, 0, 0, 0, TimeSpan.Zero);
        var old = Read(doc, before);
        var narrative = StudioNarrativeBuilder.BuildNarrative(new StudioNarrativeInput(old, "r1", 0.88, 0.08, 9.7, LocalVCritKnots: 24, LocalTakeoffKnots: 8));
        Must(old.FindObjective("cavitation_ceiling")!.Tag is { Kind: "@defaulted", Rationale: "Not known whether you stated it" } && !narrative.FullPlainText.Contains("28", StringComparison.Ordinal), narrative.FullPlainText);
        Must(narrative.GoalEvaluations.Single(r => r.GoalName == "Cavitation screen").Status == "Computed" && narrative.GoalEvaluations.Single(r => r.GoalName == "Lowest speed").Status == "Met", "the other goal still judges");
        Must(RevisionGoalTargets.FromFoilReq2(old).Defaulted.Contains("vcrit_kn"), "the scorecard shows it and judges nothing");
        Must(Read(doc, new DateTimeOffset(2027, 1, 2, 0, 0, 0, TimeSpan.Zero)).FindObjective("cavitation_ceiling")!.Tag.Kind == "@stated", "a goal of today is the person's");
        var other = doc with { Objectives = [.. doc.Objectives.Select(o => o.Key == "cavitation_ceiling" ? o with { Quantity = new(24, "kn") } : o)] };
        Must(Read(other, before).FindObjective("cavitation_ceiling")!.Tag.Kind == "@stated", "24 kn was never a default");
    }

    private static void TestMauiBriefAndArch()
    {
        const string prompt = "design a hydrofoil for wing foiling for a 90kg rider in Maui, ocean temperature 22 degree Celsius. Foiling velocity range 8kts to 25kts, primarily for wave riding rather than downwind. Surface area around 700 cm2, aspect ratio above 8.5 but no more than 11. Total foil weight less than 8kg. Fast turning, breach recovery, good pump and glide.";
        foreach (var text in new[] { prompt, prompt.Replace("degree Celsius", "degrees Celsius")
            .Replace("aspect ratio above 8.5 but no more than 11", "AR between 8.5 and 11")
            .Replace("Total foil weight less than 8kg", "foil weight < 7.5 kg") })
        {
            var doc = StudioBriefExtractor.ExtractFromPlainText(text).Document;
            Must(doc.Rider.Find("mass") is { Quantity.Value: 90, Tag.Kind: "@stated" }, "rider mass");
            Must(doc.Rider.Find("foil_mass") is { Tag.Kind: "@stated" } foil &&
                foil.Quantity.Value == (text == prompt ? 8 : 7.5), "foil mass");
            Must(doc.Water is { Temp.Value: 22, TempTag.Kind: "@stated" }, "temperature");
            Must(doc.FindConstraint("target_area")?.Quantity?.Value == 700, "area");
            Must(doc.Envelope.Any(c => c is { Key: "target_ar", Comparator: ">=", Quantity.Value: 8.5, Tag.Kind: "@stated" }) &&
                doc.Envelope.Any(c => c is { Key: "target_ar", Comparator: "<=", Quantity.Value: 11, Tag.Kind: "@stated" }), "AR bounds");
            // The ends of a range are no goals that somebody stated, and no default stands in their place.
            Must(doc.FindObjective("takeoff_speed") is { Quantity.Value: 8, Tag.Kind: "@inferred" } && doc.FindObjective("top_speed") is { Quantity.Value: 25, Tag.Kind: "@inferred" }, "the ends of the range are derived");
            var roundTrip = FoilReq2Parser.Parse(FoilReq2Serializer.Format(doc));
            Must(roundTrip.Document?.Envelope.Count(c => c.Key == "target_ar") == 2, roundTrip.ErrorMessage ?? "round trip");
        }

        using var session = new AuthoringSession();
        var seed = StudioSlashCommandParser.Parse("/seed wingfoil-surf --acknowledge-flagged");
        Must(StudioEditExecutor.ExecuteCommand(session, seed.Command!).Succeeded, "seed");
        var before = session.Snapshot();
        foreach (string phrase in new[] { "add a moustache dihedral arch", "seagull dihedral" })
            Equal("/edit dihedral moustache", StudioEditIntentExtractor.AnalyzePrompt(phrase, before.Source).ReadyPlan!.CommandBatchText);
        var parsed = StudioSlashCommandParser.Parse("/edit dihedral moustache");
        Must(parsed.IsValid, parsed.ErrorMessage ?? "arch");
        var result = StudioEditExecutor.ExecuteCommand(session, parsed.Command!);
        Must(result.Succeeded && result.MutatedGeometry, result.ReceiptLine);
        var sections = Placement.Sections(session.Snapshot().Source, [0, 0.35, 1], [0, 0.5, 1], CancellationToken.None);
        Must(sections[0].Frame.ElevationMeters == 0 && sections[1].Frame.ElevationMeters > 0 &&
            sections[2].Frame.ElevationMeters < 0, "arch profile");
        Must(StudioEditExecutor.RevertLast(session).Succeeded && session.Snapshot().SurfaceHash == before.SurfaceHash, "undo arch");
    }

    private static void TestSlashCommandsAndExecutor()
    {
        using var session = new AuthoringSession();

        // /seed
        var seedCmd = StudioSlashCommandParser.Parse("/seed wingfoil-surf --acknowledge-flagged");
        Must(seedCmd.IsValid && seedCmd.Command is StudioSlashCommand.Seed, seedCmd.ErrorMessage ?? "Parse /seed failed");
        var seedRes = StudioEditExecutor.ExecuteCommand(session, seedCmd.Command!);
        Must(seedRes.Succeeded && seedRes.MutatedGeometry, seedRes.ReceiptLine);
        AssertCopyClean(seedRes.ReceiptLine, "seed receipt");
        string r1Hash = session.Snapshot().SurfaceHash;

        // /edit washout
        var washoutCmd = StudioSlashCommandParser.Parse("/edit washout -0.6deg");
        Must(washoutCmd.IsValid && washoutCmd.Command is StudioSlashCommand.Edit, washoutCmd.ErrorMessage ?? "Parse /edit washout failed");
        var washoutRes = StudioEditExecutor.ExecuteCommand(session, washoutCmd.Command!);
        Must(washoutRes.Succeeded && washoutRes.MutatedGeometry, washoutRes.ReceiptLine);
        Must(session.Snapshot().SurfaceHash != r1Hash, "Washout edit must update SurfaceHash");
        AssertCopyClean(washoutRes.ReceiptLine, "washout receipt");

        // /edit tc
        var tcCmd = StudioSlashCommandParser.Parse("/edit tc 11.4%");
        Must(tcCmd.IsValid && tcCmd.Command is StudioSlashCommand.Edit, tcCmd.ErrorMessage ?? "Parse /edit tc failed");
        var tcRes = StudioEditExecutor.ExecuteCommand(session, tcCmd.Command!);
        Must(tcRes.Succeeded && tcRes.MutatedGeometry && tcRes.ReceiptLine.Contains("11.4%", StringComparison.Ordinal), tcRes.ReceiptLine);
        AssertCopyClean(tcRes.ReceiptLine, "tc receipt");

        // /edit span & /edit area
        var spanRes = StudioEditExecutor.ExecuteCommand(session, StudioSlashCommandParser.Parse("/edit span 920mm").Command!);
        Must(spanRes.Succeeded && spanRes.MutatedGeometry, spanRes.ReceiptLine);
        var areaRes = StudioEditExecutor.ExecuteCommand(session, StudioSlashCommandParser.Parse("/edit area 830cm2").Command!);
        Must(areaRes.Succeeded && areaRes.MutatedGeometry, areaRes.ReceiptLine);

        // /edit tip infeasible refusal (95 mm) keeps accepted bytes byte-identical and returns feasible repair command.
        byte[] beforeRefusal = session.Snapshot().Source.ToArray();
        var badTipCmd = StudioSlashCommandParser.Parse("/edit tip 95mm");
        Must(badTipCmd.IsValid, badTipCmd.ErrorMessage ?? "Parse /edit tip 95mm failed");
        var badTipRes = StudioEditExecutor.ExecuteCommand(session, badTipCmd.Command!);
        Must(!badTipRes.Succeeded && !badTipRes.MutatedGeometry, "95 mm tip corner must be refused");
        Must(session.Snapshot().Source.AsSpan().SequenceEqual(beforeRefusal), "Refused edit must leave FoilDSL bytes byte-identical");
        Must(!string.IsNullOrWhiteSpace(badTipRes.RepairCommand) && badTipRes.RepairCommand!.StartsWith("/edit tip ", StringComparison.Ordinal),
            $"Refused tip edit must offer feasible /edit tip repair command; got '{badTipRes.RepairCommand}'");
        AssertCopyClean(badTipRes.ReceiptLine, "refused tip receipt");

        // Executing the offered repair command succeeds cleanly!
        var repairParsed = StudioSlashCommandParser.Parse(badTipRes.RepairCommand!);
        Must(repairParsed.IsValid, repairParsed.ErrorMessage ?? "Repair command did not parse");
        var repairRes = StudioEditExecutor.ExecuteCommand(session, repairParsed.Command!);
        Must(repairRes.Succeeded && repairRes.MutatedGeometry, $"Repair command '{badTipRes.RepairCommand}' failed: {repairRes.ReceiptLine}");

        // /undo reverts the repair command in 1 step, restoring exact byte-identical bytes!
        var undoCmd = StudioSlashCommandParser.Parse("/undo");
        Must(undoCmd.IsValid && undoCmd.Command is StudioSlashCommand.Revert, "Parse /undo failed");
        var undoRes = StudioEditExecutor.ExecuteCommand(session, undoCmd.Command!);
        Must(undoRes.Succeeded && undoRes.MutatedGeometry, undoRes.ReceiptLine);
        Must(session.Snapshot().Source.AsSpan().SequenceEqual(beforeRefusal), "/undo must restore pre-edit FoilDSL bytes byte-for-byte");

        // Non-mutating commands: /slice, /tweak, /solve, /flow, /compare
        var sliceRes = StudioEditExecutor.ExecuteCommand(session, StudioSlashCommandParser.Parse("/slice 0.75").Command!);
        Must(sliceRes.Succeeded && !sliceRes.MutatedGeometry && Math.Abs((sliceRes.RequestedSliceEta ?? 0) - 0.75) < 1e-9, sliceRes.ReceiptLine);
        var flowRes = StudioEditExecutor.ExecuteCommand(session, StudioSlashCommandParser.Parse("/flow shear --slice -0.5").Command!);
        Must(flowRes.Succeeded && !flowRes.MutatedGeometry, flowRes.ReceiptLine);
        var solveRes = StudioEditExecutor.ExecuteCommand(session, StudioSlashCommandParser.Parse("/solve").Command!);
        Must(solveRes.Succeeded && !solveRes.MutatedGeometry, solveRes.ReceiptLine);
        var cmpRes = StudioEditExecutor.ExecuteCommand(session, StudioSlashCommandParser.Parse("/compare r1 r2").Command!);
        Must(cmpRes.Succeeded && !cmpRes.MutatedGeometry, cmpRes.ReceiptLine);
        var tweakRes = StudioEditExecutor.ExecuteCommand(session, StudioSlashCommandParser.Parse("/tweak washout -0.2deg").Command!);
        Must(tweakRes.Succeeded && tweakRes.MutatedGeometry, tweakRes.ReceiptLine);
    }

    private static void TestSlashBatchSplitAndParse()
    {
        // Trailing-backslash continuation across CRLF lines joins into one valid /seed command.
        string continued = "/seed wingfoil-surf \\\r\n  --max-span 920mm \\\r\n  --acknowledge-flagged";
        var contLines = StudioSlashCommandParser.SplitBatchCommands(continued);
        Equal(1, contLines.Count);
        Must(StudioSlashCommandParser.IsSlashBatch(continued), "Continued /seed must be recognized as slash batch");
        var contParsed = StudioSlashCommandParser.ParseBatch(continued);
        Equal(1, contParsed.Count);
        Must(contParsed[0].IsValid && contParsed[0].Command is StudioSlashCommand.Seed seed &&
             seed.MaxSpanMeters is { } sm && Math.Abs(sm - 0.92) < 1e-9 && seed.AcknowledgeFlagged,
            contParsed[0].ErrorMessage ?? "Continued /seed failed to parse");

        // Multi-line slash script skips blank lines and # comments and splits each command.
        string script = """
            # Wave 920 tuning pass
            /edit washout -0.6deg

            # Root thickness update
            /edit tc 11.4%
            /edit tip 18mm \
              --rail trailing
            """;
        var scriptLines = StudioSlashCommandParser.SplitBatchCommands(script);
        Equal(3, scriptLines.Count);
        Equal("/edit washout -0.6deg", scriptLines[0]);
        Equal("/edit tc 11.4%", scriptLines[1]);
        Equal("/edit tip 18mm --rail trailing", scriptLines[2]);
        var scriptParsed = StudioSlashCommandParser.ParseBatch(script);
        Equal(3, scriptParsed.Count);
        Must(scriptParsed.All(r => r.IsValid), "All 3 commands in script should parse cleanly");

        // Multi-line plain-English brief stays ONE cohesive brief rather than splitting into N turns.
        string brief = "88 kg wave rider\r\n25 kn steep drops\r\nstiff carbon layup";
        Must(!StudioSlashCommandParser.IsSlashBatch(brief), "Plain-English brief must not be classified as slash batch");
        var briefLines = StudioSlashCommandParser.SplitBatchCommands(brief);
        Equal(1, briefLines.Count);
        Equal("88 kg wave rider\n25 kn steep drops\nstiff carbon layup", briefLines[0]);

        // Blank and comment-only input yields empty batch.
        Equal(0, StudioSlashCommandParser.SplitBatchCommands("  \r\n# comment only\n   ").Count);
    }

    private static void TestTerminalHistory()
    {
        var history = new StudioTerminalHistory(capacity: 3);
        Equal(0, history.Count);
        Must(!history.HasEscStash, "Fresh history must not have Esc stash");

        // Ring buffer caps at capacity and deduplicates consecutive identical submissions.
        history.RecordSubmitted("/seed wingfoil-race");
        history.RecordSubmitted("/edit washout -0.5deg");
        history.RecordSubmitted("/edit washout -0.5deg");
        history.RecordSubmitted("/edit tc 11.0%");
        history.RecordSubmitted("/edit span 940mm");
        Equal(3, history.Count);

        // Interior line of a multi-line draft lets Up/Down move caret naturally unless forceHistory is set.
        string multi = "line1\nline2\nline3";
        int midCaret = "line1\nli".Length;
        var midUp = history.NavigatePrevious(multi, midCaret, forceHistory: false);
        Must(!midUp.Handled, "Up on interior line must not hijack caret");
        var midDown = history.NavigateNext(multi, midCaret, forceHistory: false);
        Must(!midDown.Handled, "Down on interior line must not hijack caret");

        // Alt+Up (forceHistory: true) walks history from interior line and stashes in-progress draft.
        var forcedUp = history.NavigatePrevious(multi, midCaret, forceHistory: true);
        Must(forcedUp.Handled && forcedUp.Text == "/edit span 940mm", $"Expected newest entry, got '{forcedUp.Text}'");
        Equal(multi, history.DraftStash);

        // Walk to oldest entry (evicted /seed wingfoil-race, oldest is /edit washout -0.5deg).
        var prev2 = history.NavigatePrevious(forcedUp.Text, forcedUp.CaretIndex);
        Equal("/edit tc 11.0%", prev2.Text);
        var prev3 = history.NavigatePrevious(prev2.Text, prev2.CaretIndex);
        Equal("/edit washout -0.5deg", prev3.Text);

        // Walk forward back to DraftStash.
        var next1 = history.NavigateNext(prev3.Text, prev3.CaretIndex);
        Equal("/edit tc 11.0%", next1.Text);
        var next2 = history.NavigateNext(next1.Text, next1.CaretIndex);
        Equal("/edit span 940mm", next2.Text);
        var restoredDraft = history.NavigateNext(next2.Text, next2.CaretIndex);
        Must(restoredDraft.Handled && restoredDraft.Text == multi, $"Expected DraftStash restored, got '{restoredDraft.Text}'");

        // Esc stashes active draft; second Esc on empty prompt keeps stash; Up on empty restores EscStash first.
        string cleared = history.StashOnEscape("draft brief\nline 2");
        Equal("", cleared);
        Must(history.HasEscStash, "Esc on non-empty draft must set HasEscStash");
        Equal("", history.StashOnEscape(""));
        Must(history.HasEscStash, "Second Esc on empty prompt must preserve EscStash");

        var escRestored = history.NavigatePrevious("", 0);
        Must(escRestored.Handled && escRestored.Text == "draft brief\nline 2", $"Expected EscStash first, got '{escRestored.Text}'");
        Must(!history.HasEscStash, "Restoring EscStash should consume it");

        var afterEscUp = history.NavigatePrevious(escRestored.Text, 2); // caret on line 1
        Must(afterEscUp.Handled && afterEscUp.Text == "/edit span 940mm", "Up from line 1 after restore must walk history");
    }

    /// <summary>Item 29: a foil with certified geometry and no P2 fact has not been sized, so P2 is clarifying, never met.</summary>
    private static void TestProofLedgerP2NeedsSizing()
    {
        string hash = new string('a', 64);
        foreach (var studio in new StudioSessionRecord?[] { null, new(Guid.NewGuid().ToString("D"), "t", DateTimeOffset.UnixEpoch, [], [], [], [], "") })
        {
            var p2 = StudioProofLedger.EvaluateGates(studio, hash, hasCertifiedGeometry: true).Gates.Single(g => g.GateId == StudioProofGateIds.P2);
            Equal(StudioProofStatus.Clarifying, p2.Status);
            Equal(StudioProofLedger.P2SizingNotRun, p2.Summary);
            AssertCopyClean(p2.Summary, "P2 before sizing");
        }
        Equal(StudioProofStatus.Unstarted, StudioProofLedger.EvaluateGates(null, hash, hasCertifiedGeometry: false).Gates.Single(g => g.GateId == StudioProofGateIds.P2).Status);
    }

    private static void TestProofLedgerStaleness()
    {
        string hashA = new string('a', 64);
        string hashB = new string('b', 64);
        string reqId = Guid.NewGuid().ToString("D");
        string simId = Guid.NewGuid().ToString("D");
        string runId = Guid.NewGuid().ToString("D");
        var now = DateTimeOffset.UtcNow;

        var studio = new StudioSessionRecord(
            Guid.NewGuid().ToString("D"),
            "Wave 920",
            now,
            [],
            [],
            [],
            [
                new StudioProofGateFact(Guid.NewGuid().ToString("D"), StudioProofGateIds.P1, StudioProofStatus.Met, now, "Design requirements settled.", ReqVersionId: reqId),
                new StudioProofGateFact(Guid.NewGuid().ToString("D"), StudioProofGateIds.P2, StudioProofStatus.Met, now, "Geometry and sizing estimate complete.", ReqVersionId: reqId, SurfaceHash: hashA),
                new StudioProofGateFact(Guid.NewGuid().ToString("D"), StudioProofGateIds.P3, StudioProofStatus.Met, now, "CFD simulation spec ready.", SimReqId: simId, SurfaceHash: hashA),
                new StudioProofGateFact(Guid.NewGuid().ToString("D"), StudioProofGateIds.P4, StudioProofStatus.Met, now, "OpenFOAM run settled.", SimReqId: simId, SurfaceHash: hashA, RunId: runId),
                new StudioProofGateFact(Guid.NewGuid().ToString("D"), StudioProofGateIds.P5, StudioProofStatus.Met, now, "Flow diagnostics and verdict complete.", SimReqId: simId, SurfaceHash: hashA, RunId: runId, BundleHash: new string('c', 64))
            ],
            "");

        var atA = StudioProofLedger.EvaluateGates(studio, hashA, hasCertifiedGeometry: true);
        Must(atA.AllMet && !atA.AnyOutOfDate, $"Expected all 5 gates Met at hashA; got {atA.Headline}");
        AssertCopyClean(atA.Headline, "proof headline at A");

        // Changing SurfaceHash deterministically flips P2..P5 (including P3..P5) to OutOfDate without mutating stored facts.
        var atB = StudioProofLedger.EvaluateGates(studio, hashB, hasCertifiedGeometry: true);
        Must(!atB.AllMet && atB.AnyOutOfDate, "Expected OutOfDate when SurfaceHash changes");
        Equal(StudioProofStatus.Met, atB.Gates.Single(g => g.GateId == StudioProofGateIds.P1).Status);
        foreach (string gateId in new[] { StudioProofGateIds.P3, StudioProofGateIds.P4, StudioProofGateIds.P5 })
        {
            var g = atB.Gates.Single(x => x.GateId == gateId);
            Equal(StudioProofStatus.OutOfDate, g.Status);
            Must(g.IsStale, $"{gateId} must be marked stale");
            AssertCopyClean(g.Summary, $"gate {gateId} summary");
        }
        AssertCopyClean(atB.Headline, "proof headline at B");
    }

    private static void TestNarrativeAndCopyClean()
    {
        var doc = FoilReq2Parser.Parse(SampleFoilReq2).Document!;
        var input = new StudioNarrativeInput(
            FoilReq: doc,
            RevisionLabel: "r2",
            SpanMeters: 0.920,
            AreaSquareMeters: 0.0830,
            AspectRatio: 10.20,
            LocalGlideLd: 25.4,
            CfdGlideLd: 24.6,
            LocalVCritKnots: 28.3,
            CfdVCritKnots: 27.6,
            LocalTakeoffKnots: 10.6,
            TipDeflectionPercentSemispan1g: 1.03,
            TipTwistWashoutDeg1g: -0.42,
            HasShearReversal: true,
            ShearReversalEtaStart: 0.89,
            ShearReversalEtaEnd: 0.95,
            HotspotPins:
            [
                new FlowHotspotPin(
                    "pin-1", "shear-reversal", "Outer tip trailing-edge shear reversal",
                    "Local streamwise skin friction turns negative near the outer tip station.",
                    0.91, 0.88, 0.10, 0.42, 0.01, -0.0004, "Cf,x", "cfdw-dw-092", "/edit washout -0.6deg")
            ]);

        var narrative = StudioNarrativeBuilder.BuildNarrative(input);
        Must(!string.IsNullOrWhiteSpace(narrative.DesignIntentRecap), "Part 1 Design Intent Recap missing");
        Must(narrative.GoalEvaluations.Count >= 3, "Part 2 Goal evaluations missing");
        Must(!string.IsNullOrWhiteSpace(narrative.QualitativeAndQuantitativeSummary), "Part 2 summary missing");
        Must(narrative.ProposedNextActions.Count is >= 2 and <= 3, "Part 3 requires 2-3 ranked actions");
        Must(narrative.SizingOnlyDisclosure is not null && narrative.SizingOnlyDisclosure.Contains("not", StringComparison.OrdinalIgnoreCase),
            "ADR-0017 mandatory sizing-only disclosure missing");
        // ANA-06: discrepancy delta = f_CFD - f_local is shown explicitly without averaging.
        Must(narrative.GoalEvaluations.Any(g => g.DiscrepancyDisplay is not null && g.DiscrepancyDisplay.Contains("-0.8", StringComparison.Ordinal)),
            "Expected explicit CFD-local discrepancy (-0.8) for L/D");

        // Explicit LAB-01 & FR-020 verification across every emitted user-facing string!
        AssertCopyClean(narrative.DesignIntentRecap, "DesignIntentRecap");
        AssertCopyClean(narrative.QualitativeAndQuantitativeSummary, "QualitativeAndQuantitativeSummary");
        AssertCopyClean(narrative.SizingOnlyDisclosure ?? "", "SizingOnlyDisclosure");
        AssertCopyClean(narrative.FullPlainText, "FullPlainText");
        foreach (var row in narrative.GoalEvaluations)
        {
            AssertCopyClean(row.GoalName, "GoalName");
            AssertCopyClean(row.TargetDisplay, "TargetDisplay");
            AssertCopyClean(row.QualitativeAssessment, "QualitativeAssessment");
            AssertCopyClean(row.Status, "GoalStatus");
        }
        foreach (var act in narrative.ProposedNextActions)
        {
            AssertCopyClean(act.Title, "ActionTitle");
            AssertCopyClean(act.ExpectedGain, "ActionGain");
            AssertCopyClean(act.TradeOff, "ActionTradeOff");
            AssertCopyClean(act.Basis, "ActionBasis");
        }
    }

    private static void TestEnvelopeStudioRoundTrip()
    {
        // RunRecord.Format upgrade check
        Equal("cfdw-project-1", RunRecord.Format(0));
        Equal("cfdw-project-1", RunRecord.Format(0, 0, false, false, false, false, hasStudio: false));
        Equal("cfdw-project-2", RunRecord.Format(0, 0, false, false, false, false, hasStudio: true));

        using var session = new AuthoringSession();
        session.Seed(new SetupSeedRequest("wingfoil-surf", AcknowledgeAllFlagged: true), Guid.NewGuid().ToString("D"));
        // Also perform an /edit area (CommitAssistantEdit path) to prove NativeProject.Read round-trips it!
        var areaRes = StudioEditExecutor.ExecuteCommand(session, StudioSlashCommandParser.Parse("/edit area 850cm2").Command!);
        Must(areaRes.Succeeded, areaRes.ReceiptLine);
        var snap = session.Snapshot();

        var foilReq = FoilReq2Parser.Parse(SampleFoilReq2).Document!;
        var foilVer = StudioRecords.CreateFoilReqVersion(foilReq, "v1.0");
        string simText = $$"""
            simreq "1.0" {
              target { revision: r2; surface_hash: "{{snap.SurfaceHash}}"; }
              scenarios {
                point drop_25kn {
                  intent: "25 kn wave drop";
                  speed: 25 kn @stated;
                  trim: hold_load(1050 N) @stated;
                  depth_ref: 0.45 m @stated;
                }
              }
              physics { regime: steady_rans_SpalartAllmaras; water: ittc_seawater(15 C); cavitation_mode: single_phase_cp_screen; }
              verification { mesher: structured @defaulted; density: standard @defaulted; yplus_p95_max: 1.0; cl_half_band: 0.001; cd_half_band: 0.0002; max_iterations: 2000; }
              execution { pressure_arm: cpu_gamg @defaulted; in_situ_interval: 500; est_wall_minutes: 12; }
            }
            """;
        var simReq = SimReqParser.Parse(simText).Document!;
        var simVer = StudioRecords.CreateSimReqVersion(simReq, "s1.0", confirmedByUser: true);

        // Long > 5,000 byte narrative text with quotes and angle brackets to stress <= 1,024 B chunking under 4,096 B/line cap.
        string longBody = string.Join(" ", Enumerable.Repeat("Glide margin < 1.5% & cavitation threshold \"25 kn\" checked over span stations.", 80));
        var longTurn = StudioRecords.CreateTurn("verdict", longBody, reqVersionId: foilVer.ReqVersionId, simReqId: simVer.SimReqId,
            acceptedId: snap.AcceptedId, surfaceHash: snap.SurfaceHash, receiptSummary: "Verdict recorded.");
        Must(longTurn.BodyLines.Count >= 5, "Long body should be split into <= 1,024 B chunks");
        foreach (string chunk in longTurn.BodyLines)
            Must(Encoding.UTF8.GetByteCount(chunk) <= StudioRecords.MaxRawChunkUtf8Bytes, "Chunk exceeded 1,024 UTF-8 bytes");

        var fact = new StudioProofGateFact(
            Guid.NewGuid().ToString("D"), StudioProofGateIds.P1, StudioProofStatus.Met, DateTimeOffset.UtcNow,
            "Design spec settled.", ReqVersionId: foilVer.ReqVersionId, AcceptedId: snap.AcceptedId, SurfaceHash: snap.SurfaceHash);

        var studio = StudioRecords.FinalizeSession(new StudioSessionRecord(
            Guid.NewGuid().ToString("D"),
            "Wave 920 Studio",
            DateTimeOffset.UtcNow,
            [foilVer],
            [simVer],
            [longTurn],
            [fact],
            ""));

        session.RecordStudioSession(studio);
        session.RecordStudio(new StudioTelemetry("studio.command", "OK", DurationMs: 4.2, CommandKind: "edit", SurfaceHash12: snap.SurfaceHash[..12]));
        Must(session.ReadLocalEvents().Any(e => e.Operation == "studio.command" && e.Studio?.CommandKind == "edit"),
            "RecordStudio must emit telemetry onto session ring");

        byte[] image = session.SaveImage();
        Equal("cfdw-project-2", NativeProject.FormatOf(image));
        string text = Encoding.UTF8.GetString(image);
        foreach (string line in text.Split('\n'))
            Must(Encoding.UTF8.GetByteCount(line.TrimEnd('\r')) <= 4096, "Encoded .cfdw.json line exceeded 4,096 UTF-8 bytes");

        using var reopened = new AuthoringSession();
        reopened.Reopen(image);
        var loadedStudio = reopened.ReadStudioSession();
        Must(loadedStudio is not null, "Reopened session missing Envelope.Studio");
        Equal(studio.ContentHash, loadedStudio!.ContentHash);
        Equal(longBody, StudioRecords.JoinChunks(loadedStudio.Turns[0].BodyLines));
        Must(StudioRecords.VerifySessionHash(loadedStudio), "Reopened studio hash failed verification");

        // Tampering with ContentHash is refused on NativeProject.Read with DOC-INTEGRITY.
        string tamperedText = text.Replace(studio.ContentHash, new string('0', 64), StringComparison.Ordinal);
        Refuses("DOC-INTEGRITY", () => NativeProject.Read(Encoding.UTF8.GetBytes(tamperedText)));
    }

    private static void TestSeedMaxSpanEnforcement()
    {
        using var raceSession = new AuthoringSession();
        var raceSeed = StudioSlashCommandParser.Parse("/seed wingfoil-race --max-span 920mm --acknowledge-flagged");
        Must(raceSeed.IsValid && raceSeed.Command is not null, raceSeed.ErrorMessage ?? "Parse race /seed failed");
        var raceRes = StudioEditExecutor.ExecuteCommand(raceSession, raceSeed.Command!);
        Must(raceRes.Succeeded && raceRes.MutatedGeometry, raceRes.ReceiptLine);
        var raceEst = WingEstimates.From(raceSession.Snapshot().Source, "accepted", 0);
        Must(raceEst.SpanMeters <= 0.9205, $"Expected seeded race span <= 0.9205 m when --max-span 920mm is stated, got {raceEst.SpanMeters:F4} m.");

        using var freerideSession = new AuthoringSession();
        var freeSeed = StudioSlashCommandParser.Parse("/seed wingfoil-freeride --max-span 950mm --acknowledge-flagged");
        Must(freeSeed.IsValid && freeSeed.Command is not null, freeSeed.ErrorMessage ?? "Parse freeride /seed failed");
        var freeRes = StudioEditExecutor.ExecuteCommand(freerideSession, freeSeed.Command!);
        Must(freeRes.Succeeded && freeRes.MutatedGeometry, freeRes.ReceiptLine);
        var freeEst = WingEstimates.From(freerideSession.Snapshot().Source, "accepted", 0);
        Must(freeEst.SpanMeters <= 0.9505, $"Expected seeded freeride span <= 0.9505 m when --max-span 950mm is stated, got {freeEst.SpanMeters:F4} m.");
    }

    private static void TestBriefExtractorAndSeedCompiler()
    {
        const string waveFreerideBrief = """
            create a new wingfoil foil, target requirements - 90KG rider, wind range 12kts to 30kts, foiling velocity range 8kts to 25 kts, min cavitation speed 30kts, purpose free-ride bump and jump as well as wave riding (waist high to double overhead sizes). Some goals:
            - pitch stable
            - low stall speed and good glide for transitions moreso than for pure downwind ability
            - strong acceleration moreso than topend speed
            - resilient to ventilation (tip breaches)
            - stiff AND strong ... can be jumped high
            - must be under 950mm in span
            - targetr for tight turns and loose rail-to-rail ability
            """;

        var extracted = StudioBriefExtractor.ExtractFromPlainText(waveFreerideBrief);
        Must(extracted.MatchedAnyField, "Wave/freeride brief must match deterministic fields");
        Must(extracted.RequestsImmediateSeed, "'create a new wingfoil foil...' must request immediate seed");
        Equal("wingfoil-freeride", extracted.Document.Brief.Discipline);

        var mass = extracted.Document.Rider.Find("mass");
        Must(mass is not null && mass.Tag.Kind == "@stated" && mass.Quantity.TryToKg(out double kg) && Math.Abs(kg - 90.0) < 1e-6,
            "Rider mass 90 kg @stated missing");

        var maxSpan = extracted.Document.FindConstraint("max_span");
        Must(maxSpan?.Quantity is { } sq && maxSpan.Tag.Kind == "@stated" && sq.TryToMeters(out double sm) && Math.Abs(sm - 0.95) < 1e-6,
            "max_span <= 950 mm @stated missing");

        var cav = extracted.Document.FindObjective("cavitation_ceiling");
        Must(cav?.Quantity is { } cq && cav.Tag.Kind == "@stated" && cq.TryToKnots(out double ckn) && Math.Abs(ckn - 30.0) < 1e-6,
            "cavitation_ceiling >= 30 kn @stated missing");

        Must(extracted.Request?.SpeedRange?.LowKn == 8.0 && extracted.Document.FindObjective("takeoff_speed") is { Quantity.Value: 8, Tag.Kind: "@inferred" },
            "the range of speeds is read, and its low end is no stated take-off");

        Must(extracted.Document.Stiffness?.Laminate == "ud-hm-carbon-175", "Expected HM carbon laminate on stiff jump brief");

        string seedCmd = StudioBriefExtractor.BuildSeedCommand(extracted.Document);
        Must(seedCmd.Contains("/seed wingfoil-freeride", StringComparison.Ordinal) &&
             seedCmd.Contains("--max-span 950mm", StringComparison.Ordinal) &&
             seedCmd.Contains("--rider-kg 90", StringComparison.Ordinal),
            $"Unexpected compiled seed command: '{seedCmd}'");

        var parsedSeed = StudioSlashCommandParser.Parse(seedCmd);
        Must(parsedSeed.IsValid && parsedSeed.Command is StudioSlashCommand.Seed, parsedSeed.ErrorMessage ?? "Compiled seed command failed to parse");

        // Pure wingfoil wave brief (no freeride) maps to wingfoil-surf (never wingfoil-race or downwind).
        var pureWave = StudioBriefExtractor.ExtractFromPlainText("wingfoil wave carving for 82 kg rider, span < 880 mm, not for racing");
        Must(pureWave.MatchedAnyField && !pureWave.RequestsImmediateSeed, "Pure wave note should match without immediate seed");
        Equal("wingfoil-surf", pureWave.Document.Brief.Discipline);

        // RF-4 regression guards:
        // (a) non-discipline "does not cavitate" must not swallow trailing "for wave carving"
        var nonDiscNot = StudioBriefExtractor.ExtractFromPlainText("create a wingfoil foil that does not cavitate under 30 kn for wave carving");
        Must(nonDiscNot.MatchedAnyField && nonDiscNot.RequestsImmediateSeed, "Expected wave carving seed brief to match");
        Equal("wingfoil-surf", nonDiscNot.Document.Brief.Discipline);
        Must(nonDiscNot.Document.FindConstraint("max_span")?.Tag.Kind != "@stated", "Must not invent max_span from 'under 30 kn'");

        // (b) "not for racing but for wave riding" strips only "not for racing" and keeps "wave riding"
        var contrastNot = StudioBriefExtractor.ExtractFromPlainText("wingfoil foil not for racing but for wave riding");
        Equal("wingfoil-surf", contrastNot.Document.Brief.Discipline);

        // (c) Non-span lengths ("depth under 0.5 m", "mast under 85 cm"), small equipment masses ("6 kg board"),
        //     and large hand-wing areas ("5.0 m2 wing") must not clobber foil span, rider mass, or Unicode cm² foil area.
        var multiQty = StudioBriefExtractor.ExtractFromPlainText(
            "riding depth under 0.5 m, mast under 85 cm, 6 kg board, 90 kg rider, 5.0 m2 wing, 1150 cm\u00B2 foil, must not exceed 910mm in span");
        Must(multiQty.MatchedAnyField, "Multi-quantity brief must match");
        var mqMass = multiQty.Document.Rider.Find("mass");
        Must(mqMass is not null && mqMass.Quantity.TryToKg(out double mqKg) && Math.Abs(mqKg - 90.0) < 1e-6,
            $"Expected 90 kg rider (skipping 6 kg board), got {mqMass?.Quantity.Format()}");
        var mqArea = multiQty.Document.FindConstraint("target_area");
        Must(mqArea?.Quantity is { } mqa && mqa.TryToSquareMeters(out double mqAm2) && Math.Abs(mqAm2 - 0.115) < 1e-6,
            $"Expected 1150 cm2 foil area (skipping 5.0 m2 wing, supporting Unicode cm²), got {mqArea?.Quantity?.Format()}");
        var mqSpan = multiQty.Document.FindConstraint("max_span");
        Must(mqSpan?.Quantity is { } mqs && mqs.TryToMeters(out double mqSm) && Math.Abs(mqSm - 0.91) < 1e-6,
            $"Expected 910 mm max_span (ignoring 0.5 m depth and 85 cm mast), got {mqSpan?.Quantity?.Format()}");

        // (d) Depth-only note without "span" must NOT state max_span.
        var depthOnly = StudioBriefExtractor.ExtractFromPlainText("riding depth under 0.5 m, 88 kg rider");
        Must(depthOnly.Document.FindConstraint("max_span")?.Tag.Kind != "@stated",
            "Depth 'under 0.5 m' without 'span' keyword must not mutate max_span to @stated");
    }

    private static void TestFr360OfflinePresetTargets()
    {
        const string prompt = "surf wing, 90 kg rider, 10 to 20 kn, area 850 cm2, span under 920 mm, root chord 115 mm, tip chord 20% of root, rounded tips";
        var extracted = StudioBriefExtractor.ExtractFromPlainText(prompt);
        Must(extracted.MatchedAnyField && extracted.Request is not null, "FR-360 prompt did not extract");

        // 1. Even doc-only BuildSeedCommand carries --taper
        string docOnlyCmd = StudioBriefExtractor.BuildSeedCommand(extracted.Document);
        Must(docOnlyCmd.Contains("--taper 0.2", StringComparison.Ordinal), $"FR-360 doc-only dropped tip share (--taper): '{docOnlyCmd}'");

        // 2. CompileOfflinePreset uses the same WingRequest numbers: carries taper, root chord, strict span, rounding, and names speeds as not used.
        var compiled = StudioBriefExtractor.CompileOfflinePreset(extracted.Document, extracted.Request, acknowledgeFlagged: true, rawText: prompt);
        string seedCmd = compiled.Command;
        Must(seedCmd.Contains("--max-span 919mm", StringComparison.Ordinal), $"FR-360 strict span wrong: '{seedCmd}'");
        Must(seedCmd.Contains("--taper 0.2", StringComparison.Ordinal), $"FR-360 dropped tip share (--taper): '{seedCmd}'");
        Must(seedCmd.Contains("--root-chord 115mm", StringComparison.Ordinal), $"FR-360 dropped root chord (--root-chord): '{seedCmd}'");
        Must(seedCmd.Contains("--tip-round", StringComparison.Ordinal), $"FR-360 dropped tip rounding (--tip-round): '{seedCmd}'");
        Must(compiled.NotUsed.Any(u => u.Contains("speeds (10, 20 kn)", StringComparison.Ordinal) && u.Contains("without speed screening", StringComparison.Ordinal)),
            $"FR-360 did not name speeds as not used: {string.Join(" | ", compiled.NotUsed)}");

        var parsed = StudioSlashCommandParser.Parse(seedCmd);
        Must(parsed.IsValid && parsed.Command is StudioSlashCommand.Seed, parsed.ErrorMessage ?? $"Failed to parse '{seedCmd}'");

        using var session = new AuthoringSession();
        var outcome = StudioEditExecutor.ExecuteCommand(session, parsed.Command!);
        Must(outcome.Succeeded, $"Seed failed: {outcome.ReceiptLine}");
        byte[] source = session.Snapshot().Source;
        var est = WingEstimates.From(source, "check", 0);
        double taper = est.TipChordBeforeRoundingMeters / est.RootChordMeters;
        Must(Math.Abs(taper - 0.20) <= 0.015, $"FR-360 tip share lost on seeded wing: got {taper:0.###} ({seedCmd})");
        Must(Math.Abs(est.RootChordMeters * 1000.0 - 115.0) < 0.05, $"FR-360 root chord target missed on seeded wing: expected 115.0 mm, got {est.RootChordMeters * 1000:0.0} mm");
        Must(est.OverallSpanMeters < 0.92, $"FR-360 strict span violated: got {est.OverallSpanMeters * 1000:0.0} mm");
        var corners = TipCornerState.Of(source);
        Must(corners is { LeadingRadiusMeters: > 0, TrailingRadiusMeters: > 0 }, $"FR-360 rounding lost on seeded wing: {corners}");

        // 3. Explicit tip corner radius reaches the command and wing; lower-only root chord & ellipse shape are named in NotUsed.
        const string radiusPrompt = "surf wing, 90 kg rider, 10 to 18 kn, area 850 cm2, root chord at least 140 mm, rounded tips radius 2 mm, an ellipse";
        var ex2 = StudioBriefExtractor.ExtractFromPlainText(radiusPrompt);
        var comp2 = StudioBriefExtractor.CompileOfflinePreset(ex2.Document, ex2.Request, acknowledgeFlagged: true, rawText: radiusPrompt);
        Must(comp2.Command.Contains("--tip-le 2mm", StringComparison.Ordinal) && comp2.Command.Contains("--tip-te 2mm", StringComparison.Ordinal),
            $"FR-360 explicit corner radii dropped: '{comp2.Command}'");
        Must(comp2.NotUsed.Any(u => u.Contains("root chord lower bound", StringComparison.Ordinal)), $"Missing lower-only root chord notice: {string.Join(" | ", comp2.NotUsed)}");
        Must(comp2.NotUsed.Any(u => u.Contains("sheared ellipse", StringComparison.Ordinal)), $"Missing ellipse notice: {string.Join(" | ", comp2.NotUsed)}");
        var parsed2 = StudioSlashCommandParser.Parse(comp2.Command);
        Must(parsed2.IsValid && parsed2.Command is StudioSlashCommand.Seed, parsed2.ErrorMessage ?? $"Failed to parse '{comp2.Command}'");
        using var session2 = new AuthoringSession();
        var out2 = StudioEditExecutor.ExecuteCommand(session2, parsed2.Command!);
        Must(out2.Succeeded, $"Seed2 failed: {out2.ReceiptLine}");
        var corners2 = TipCornerState.Of(session2.Snapshot().Source);
        Must(corners2 is { LeadingRadiusMeters: >= 0.00199, TrailingRadiusMeters: >= 0.00199 }, $"FR-360 explicit 2mm radii lost: {corners2}");
    }

    private static void TestFr360RootChordTargetMetOrNamedMissed()
    {
        // 1. Feasible larger root-chord target (140 mm) must be met to the printed digit (not treated as a soft ceiling yielding ~115 mm).
        const string largeRcPrompt = "surf wing, 90 kg rider, 10 to 20 kn, area 850 cm2, span under 920 mm, root chord 140 mm, tip chord 20% of root";
        var ex = StudioBriefExtractor.ExtractFromPlainText(largeRcPrompt);
        var comp = StudioBriefExtractor.CompileOfflinePreset(ex.Document, ex.Request, acknowledgeFlagged: true, rawText: largeRcPrompt);
        var parsed = StudioSlashCommandParser.Parse(comp.Command);
        Must(parsed.IsValid && parsed.Command is StudioSlashCommand.Seed, parsed.ErrorMessage ?? $"Failed to parse '{comp.Command}'");
        using var session = new AuthoringSession();
        var outcome = StudioEditExecutor.ExecuteCommand(session, parsed.Command!);
        Must(outcome.Succeeded, $"Seed failed: {outcome.ReceiptLine}");
        var est = WingEstimates.From(session.Snapshot().Source, "check", 0);
        Must(Math.Abs(est.RootChordMeters * 1000.0 - 140.0) < 0.05,
            $"FR-360 root chord target 140 mm became a soft ceiling: built {est.RootChordMeters * 1000:0.0} mm");

        // 2. Impossible root-chord target (22 mm at taper 0.2 -> TipChord floor forces >= 25 mm) must be named as missed.
        var impossible = StudioSlashCommandParser.Parse("/seed wingfoil-surf --max-span 900mm --area 850cm2 --taper 0.2 --root-chord 22mm --acknowledge-flagged");
        Must(impossible.IsValid && impossible.Command is StudioSlashCommand.Seed, impossible.ErrorMessage ?? "parse failed");
        using var session2 = new AuthoringSession();
        var out2 = StudioEditExecutor.ExecuteCommand(session2, impossible.Command!);
        Must(out2.Succeeded, $"Seed2 failed: {out2.ReceiptLine}");
        var est2 = WingEstimates.From(session2.Snapshot().Source, "check", 0);
        bool met2 = Math.Abs(est2.RootChordMeters * 1000.0 - 22.0) < 0.05;
        Must(!met2 && out2.ReceiptLine.Contains("root chord", StringComparison.OrdinalIgnoreCase) && out2.ReceiptLine.Contains("22", StringComparison.Ordinal),
            $"FR-360 missed root chord target was not named in receipt: built {est2.RootChordMeters * 1000:0.0} mm, receipt='{out2.ReceiptLine}'");
    }

    private static void TestSlashEditPlanformParityAndSiblings()
    {
        using var session = new AuthoringSession();
        var seedCmd = StudioSlashCommandParser.Parse("/seed wingfoil-freeride --max-span 950mm --area 800cm2 --rider-kg 90 --acknowledge-flagged");
        Must(seedCmd.IsValid && seedCmd.Command is not null, "Seed parse failed");
        Must(StudioEditExecutor.ExecuteCommand(session, seedCmd.Command!).Succeeded, "Seed execution failed");

        var r1 = session.Snapshot();
        var r1Guide = GuidedNextActions.Snapshot(r1.Source, r1.AcceptedId, false, false, null);
        double r1SpanMm = r1Guide.SpanMeters * 1000.0;
        double r1TipMm = r1Guide.TipFlatEdgeMeters * 1000.0;

        // S3: /edit tip 6mm --rail both MUST set BOTH leading and trailing corner radii to 6.0 mm atomically.
        var bothCmd = StudioSlashCommandParser.Parse("/edit tip 6mm --rail both");
        Must(bothCmd.IsValid && bothCmd.Command is not null, bothCmd.ErrorMessage ?? "Parse --rail both failed");
        var bothRes = StudioEditExecutor.ExecuteCommand(session, bothCmd.Command!);
        Must(bothRes.Succeeded && bothRes.MutatedGeometry, bothRes.ReceiptLine);
        var afterBoth = GuidedNextActions.Snapshot(session.Snapshot().Source, session.CurrentAcceptedId!, false, false, null);
        Must(Math.Abs(afterBoth.LeadingCornerRadiusMeters * 1000.0 - 6.0) < 0.05 &&
             Math.Abs(afterBoth.TrailingCornerRadiusMeters * 1000.0 - 6.0) < 0.05,
            $"Expected both LE and TE corners = 6.0 mm on '--rail both', got LE={afterBoth.LeadingCornerRadiusMeters * 1000.0:F2} mm, TE={afterBoth.TrailingCornerRadiusMeters * 1000.0:F2} mm.");
        Must(StudioEditExecutor.RevertLast(session).Succeeded, "Undo --rail both failed");

        // /edit tip-chord, /edit taper, /edit ar, /edit sweep, /edit straighten, /edit tip radius|round|sharp
        var sweepCmd = StudioSlashCommandParser.Parse("/edit sweep +3deg --rail leading");
        Must(sweepCmd.IsValid && sweepCmd.Command is not null, sweepCmd.ErrorMessage ?? "Parse /edit sweep failed");
        var sweepRes = StudioEditExecutor.ExecuteCommand(session, sweepCmd.Command!);
        Must(sweepRes.Succeeded && sweepRes.MutatedGeometry, sweepRes.ReceiptLine);

        var tipChordCmd = StudioSlashCommandParser.Parse("/edit tip-chord 35mm");
        Must(tipChordCmd.IsValid && tipChordCmd.Command is not null, tipChordCmd.ErrorMessage ?? "Parse /edit tip-chord failed");
        var tipChordRes = StudioEditExecutor.ExecuteCommand(session, tipChordCmd.Command!);
        Must(tipChordRes.Succeeded && tipChordRes.MutatedGeometry, tipChordRes.ReceiptLine);
        var afterTipChord = GuidedNextActions.Snapshot(session.Snapshot().Source, session.CurrentAcceptedId!, false, false, null);
        Must(Math.Abs(afterTipChord.TipFlatEdgeMeters * 1000.0 - 35.0) < 0.1,
            $"Expected tip chord 35.0 mm, got {afterTipChord.TipFlatEdgeMeters * 1000.0:F2} mm.");

        // Below minimum tip chord (< 5 mm) must refuse cleanly via AdmitRailEdit without mutating bytes.
        byte[] beforeBadTipChord = session.Snapshot().Source;
        var badTipChord = StudioEditExecutor.ExecuteCommand(session, StudioSlashCommandParser.Parse("/edit tip-chord 2mm").Command!);
        Must(!badTipChord.Succeeded && !badTipChord.MutatedGeometry && session.Snapshot().Source.AsSpan().SequenceEqual(beforeBadTipChord),
            "Infeasible /edit tip-chord 2mm must refuse and preserve bytes.");

        var straightenCmd = StudioSlashCommandParser.Parse("/edit straighten 85% --rail trailing");
        Must(straightenCmd.IsValid && straightenCmd.Command is not null, straightenCmd.ErrorMessage ?? "Parse /edit straighten failed");
        var straightenRes = StudioEditExecutor.ExecuteCommand(session, straightenCmd.Command!);
        Must(straightenRes.Succeeded && straightenRes.MutatedGeometry, straightenRes.ReceiptLine);

        var tipRadiusShapeCmd = StudioSlashCommandParser.Parse("/edit tip radius");
        Must(tipRadiusShapeCmd.IsValid && tipRadiusShapeCmd.Command is not null, tipRadiusShapeCmd.ErrorMessage ?? "Parse /edit tip radius failed");
        var tipRadiusShapeRes = StudioEditExecutor.ExecuteCommand(session, tipRadiusShapeCmd.Command!);
        Must(tipRadiusShapeRes.Succeeded && tipRadiusShapeRes.MutatedGeometry, tipRadiusShapeRes.ReceiptLine);
        var afterShape = GuidedNextActions.Snapshot(session.Snapshot().Source, session.CurrentAcceptedId!, false, false, null);
        Equal("radius", afterShape.TipCornerShape);

        // S7b: IsDelta (+/-) on span, area, tip, tip-chord
        double spanBeforeDelta = afterShape.SpanMeters * 1000.0;
        var deltaSpanRes = StudioEditExecutor.ExecuteCommand(session, StudioSlashCommandParser.Parse("/edit span +25mm").Command!);
        Must(deltaSpanRes.Succeeded && deltaSpanRes.MutatedGeometry, deltaSpanRes.ReceiptLine);
        double spanAfterDelta = WingEstimates.From(session.Snapshot().Source, "accepted", 0).SpanMeters * 1000.0;
        Must(Math.Abs(spanAfterDelta - (spanBeforeDelta + 25.0)) < 0.5,
            $"Expected /edit span +25mm to add 25 mm ({spanBeforeDelta + 25.0:F1} mm), got {spanAfterDelta:F1} mm.");

        // /edit taper and /edit ar
        var taperCmd = StudioSlashCommandParser.Parse("/edit taper 0.30");
        Must(taperCmd.IsValid && taperCmd.Command is not null, taperCmd.ErrorMessage ?? "Parse /edit taper failed");
        Must(StudioEditExecutor.ExecuteCommand(session, taperCmd.Command!).Succeeded, "Execute /edit taper failed");

        var arCmd = StudioSlashCommandParser.Parse("/edit ar 8.6");
        Must(arCmd.IsValid && arCmd.Command is not null, arCmd.ErrorMessage ?? "Parse /edit ar failed");
        Must(StudioEditExecutor.ExecuteCommand(session, arCmd.Command!).Succeeded, "Execute /edit ar failed");

        // S7a & S8: Inapplicable --rail/--sweep on span/area/washout/tc and unknown trailing /tweak flags MUST be rejected.
        Must(!StudioSlashCommandParser.Parse("/edit span 920mm --rail trailing").IsValid, "Inapplicable --rail on /edit span must fail syntax/option validation (S7a)");
        Must(!StudioSlashCommandParser.Parse("/edit area 800cm2 --sweep +2deg").IsValid, "Inapplicable --sweep on /edit area must fail validation (S7a)");
        Must(!StudioSlashCommandParser.Parse("/tweak sweep +2deg --bogus 1").IsValid, "Unknown /tweak flag must fail validation (S8)");
        Must(!StudioSlashCommandParser.Parse("/tweak sweep +2deg --rail sideways").IsValid, "Invalid /tweak --rail value must fail validation (S8)");
        Must(StudioSlashCommandParser.Parse("/flow yplus").IsValid, "/flow yplus must parse cleanly (S9)");
    }

    private static void TestBriefExtractorComparatorsRangesAndOpenWingGuard()
    {
        const string operatorTurn1Brief = """
            create a new foil for wingfoiling in free-ride (bump and jump) and wave-riding
            target conditions
            - 90KG rider
            - wind speeds 12kts-30kts
            - board/foil speeds (when at foil) 8kts to 20+ kts
            - cavitation speed ~30kts
            - Constraints
              - Limit span to under 950mm
              - AR > 8
              - Area in range of 600-800 cm2
            """;

        var ex = StudioBriefExtractor.ExtractFromPlainText(operatorTurn1Brief);
        Must(ex.MatchedAnyField && ex.RequestsImmediateSeed, "Operator Turn 1 brief must extract fields and request seed");
        var arC = ex.Document.FindConstraint("target_ar");
        Must(arC is not null && arC.Tag.Kind == "@stated" && arC.Comparator == ">=" && arC.Quantity is { } arq && Math.Abs(arq.Value - 8.0) < 1e-6,
            $"Expected target_ar >= 8 @stated from 'AR > 8' (S2), got comparator='{arC?.Comparator}' val='{arC?.Quantity?.Value}' tag='{arC?.Tag.Kind}'.");
        var areaC = ex.Document.FindConstraint("target_area");
        Must(areaC is not null && areaC.Tag.Kind == "@inferred" && areaC.Quantity is { } am && Math.Abs(am.Value - 700.0) < 1e-6,
            $"Expected target_area ~ 700 cm2, marked as derived, from '600-800 cm2' (S2; nobody typed 700), got '{areaC?.Quantity?.Format()}'.");

        // S1: "make the foil tip chord smaller and rounder" MUST NOT set RequestsImmediateSeed!
        var editLike = StudioBriefExtractor.ExtractFromPlainText("make the foil tip chord smaller and rounder");
        Must(!editLike.RequestsImmediateSeed, "'make the foil tip chord smaller and rounder' must not trigger RequestsImmediateSeed (S1).");
    }

    private static void TestEditIntentExtractorAndComparativeGrilling()
    {
        using var session = new AuthoringSession();
        StudioEditExecutor.ExecuteCommand(
            session,
            StudioSlashCommandParser.Parse("/seed wingfoil-freeride --max-span 950mm --area 800cm2 --rider-kg 90 --acknowledge-flagged").Command!);
        var r1 = session.Snapshot();
        var r1Guide = GuidedNextActions.Snapshot(r1.Source, r1.AcceptedId, false, false, null);

        // 1. Exact operator Turn 2 prompt uses comparative words ("smaller", "more rounded", "more ... sweep", "straighter")
        //    -> Ruling #2: comparative words MUST enter NeedsGrilling (never silently guess numbers, never return None).
        const string turn2 = "make the tip chord smaller and more rounded, add more leading edge sweep and straighter trailing edge";
        var analysis = StudioEditIntentExtractor.AnalyzePrompt(turn2, r1.Source);
        Equal(StudioEditAnalysisKind.NeedsGrilling, analysis.Kind);
        Must(analysis.GrillSession is { ActiveQuestion: not null } grill && grill.TotalComparativeQuestions == 4,
            $"Expected 4 comparative grilling questions on Turn 2, got Kind={analysis.Kind}, Total={analysis.GrillSession?.TotalComparativeQuestions}");

        // Answer all 4 comparative questions serially (picking option "1" or custom values) and verify canonical 4-stage execution produces Certified r2!
        var curSession = analysis.GrillSession!;
        StudioEditExecutionPlan? finalPlan = null;
        int steps = 0;
        while (!curSession.IsComplete && steps < 8)
        {
            AssertCopyClean(curSession.ActiveQuestion!.Prompt, $"grill Q{steps + 1} prompt");
            foreach (var opt in curSession.ActiveQuestion.Options)
                AssertCopyClean(opt.Label, $"grill Q{steps + 1} option");
            var stepOut = StudioEditIntentExtractor.ResolveGrillStep(curSession, "1");
            Must(stepOut.Succeeded, $"Grill step {steps + 1} failed: {stepOut.ReceiptLine}");
            AssertCopyClean(stepOut.ReceiptLine, $"grill step {steps + 1} receipt");
            curSession = stepOut.Session;
            finalPlan = stepOut.ReadyPlan;
            steps++;
        }
        Equal(4, steps);
        Must(curSession.IsComplete && finalPlan is not null, "Completing all 4 grill questions must emit ReadyPlan");

        // Verify Canonical 4-Stage Order: Stage 1 (Sweep) -> Stage 2 (Chord/Dimension) -> Stage 3 (Straighten) -> Stage 4 (Corners/Cap)
        var stages = finalPlan!.OrderedClauses.Select(c => c.CanonicalStage).ToArray();
        for (int i = 1; i < stages.Length; i++)
            Must(stages[i] >= stages[i - 1], $"Clauses must execute in non-decreasing canonical stage order 1..4, got [{string.Join(", ", stages)}]");

        var execOut = StudioEditIntentExtractor.ExecutePlan(session, finalPlan);
        Must(execOut.Succeeded && execOut.MutatedGeometry, $"ExecutePlan failed: {execOut.ReceiptLine}");
        var r2 = session.Snapshot();
        Must(!r1.Source.AsSpan().SequenceEqual(r2.Source), "r2 bytes must differ from r1");
        Equal(GeometryStatus.Certified, Geometry.Assess(FoilSource.Parse(r2.Source)).Status);
        var r2Guide = GuidedNextActions.Snapshot(r2.Source, r2.AcceptedId, false, false, null);
        Must(r2Guide.TipFlatEdgeMeters < r1Guide.TipFlatEdgeMeters, "r2 effective tip chord must be smaller than r1");
        Must(r2Guide.TipCornerShape is "radius" or "round" && r2Guide.LeadingCornerRadiusMeters > 0.0, "r2 tip corners must be rounded");

        // 2. Fully quantified multi-clause NL prompt has 0 comparative ambiguity -> ReadyToExecute immediately (auto-run on Return!).
        const string quantified = "set tip chord to 34mm, add 3 deg leading edge sweep, straighten trailing edge 80%, set tip corners to 8mm";
        var quantAnalysis = StudioEditIntentExtractor.AnalyzePrompt(quantified, r1.Source);
        Equal(StudioEditAnalysisKind.ReadyToExecute, quantAnalysis.Kind);
        Must(quantAnalysis.ReadyPlan is not null && quantAnalysis.ReadyPlan.OrderedClauses.Count == 4, "Quantified 4-clause prompt must build 4-clause ReadyPlan");

        // 3. All-or-nothing clause segmentation: mixed recognized + unrecognized clause MUST fail closed as UnresolvedClause (never partial drop!).
        var mixed = StudioEditIntentExtractor.AnalyzePrompt("make the tip chord smaller and attach fuselage torpedo", r1.Source);
        Equal(StudioEditAnalysisKind.UnresolvedClause, mixed.Kind);
        Must(!string.IsNullOrWhiteSpace(mixed.UnresolvedClause), "UnresolvedClause must identify the unhandled clause");
    }

    private static void TestSetChordDimensionValidatorSchemaAndPlanning()
    {
        using var session = new AuthoringSession();
        StudioEditExecutor.ExecuteCommand(
            session,
            StudioSlashCommandParser.Parse("/seed wingfoil-freeride --max-span 950mm --area 800cm2 --rider-kg 90 --acknowledge-flagged").Command!);
        var r1 = session.Snapshot();
        var input = new AssistantValidationInput(AssistantArea.Cad, AssistantProposalKind.GeometryEdit, CurrentAcceptedId: r1.AcceptedId);

        // 1. Validate SetChordDimension combined with AdjustRailSweep and SetTipCornerShape.
        string validJson = $$"""
            {
              "kind": "geometry-edit",
              "baseAcceptedId": "{{r1.AcceptedId}}",
              "edits": [
                { "op": "AdjustRailSweep", "rail": "leading", "sweepDeltaDeg": 2.5, "straightenFactor": 0.0 },
                { "op": "SetChordDimension", "chord": "tip-chord", "targetMm": 30.0 },
                { "op": "AdjustRailSweep", "rail": "trailing", "sweepDeltaDeg": 0.0, "straightenFactor": 0.7 },
                { "op": "SetTipCornerShape", "shape": "radius" }
              ],
              "provenance": [
                { "fieldName": "edits[1]", "tag": "Stated", "valueDisplay": "30.0 mm tip chord", "reason": "Smaller tip chord" }
              ]
            }
            """;
        var validated = AssistantValidators.ValidateResponse(validJson, input);
        Must(validated.Verdict == CfdWorkbench.Core.SolverSetup.AssistantVerdict.Shown && validated.GeometryEdit is not null,
            $"Expected SetChordDimension proposal Shown, got {validated.Verdict}: {validated.Reason} ({validated.Message})");
        Equal(4, validated.GeometryEdit!.Operations.Count);

        // 2. Out-of-bounds targetMm (< 5 mm) and invalid chord name are Refused (never clamped).
        string tooSmallJson = $$"""
            {
              "kind": "geometry-edit",
              "baseAcceptedId": "{{r1.AcceptedId}}",
              "edits": [{ "op": "SetChordDimension", "chord": "tip-chord", "targetMm": 2.0 }],
              "provenance": [{ "fieldName": "edits[0]", "tag": "Stated", "valueDisplay": "2 mm", "reason": "Too small" }]
            }
            """;
        Equal(CfdWorkbench.Core.SolverSetup.AssistantVerdict.Refused, AssistantValidators.ValidateResponse(tooSmallJson, input).Verdict);

        string badChordJson = $$"""
            {
              "kind": "geometry-edit",
              "baseAcceptedId": "{{r1.AcceptedId}}",
              "edits": [{ "op": "SetChordDimension", "chord": "mid-chord", "targetMm": 30.0 }],
              "provenance": [{ "fieldName": "edits[0]", "tag": "Stated", "valueDisplay": "30 mm", "reason": "Invalid chord" }]
            }
            """;
        Equal(CfdWorkbench.Core.SolverSetup.AssistantVerdict.Refused, AssistantValidators.ValidateResponse(badChordJson, input).Verdict);

        // 3. Schema & Inventory & V3 Eval Suite integrity (SEC-4).
        string schema = AssistantResponseContracts.For(AssistantProposalKind.GeometryEdit).RenderJsonSchema() ?? "";
        Must(schema.Contains("\"SetChordDimension\"", StringComparison.Ordinal) &&
             schema.Contains("\"tip-chord\"", StringComparison.Ordinal) &&
             schema.Contains("\"targetMm\"", StringComparison.Ordinal),
            "GeometryEdit JSON schema must advertise SetChordDimension, tip-chord, and targetMm");
        foreach (string banned in new[] { "\"minimum\"", "\"maximum\"", "\"minLength\"", "\"maxLength\"", "\"minItems\"" })
            Must(!schema.Contains(banned, StringComparison.Ordinal), $"GeometryEdit JSON schema emitted banned keyword {banned}");
        Equal(0, AssistantContractInventory.Unread(AssistantResponseContracts.All).Count);

        var suite = AssistantEvalSuite.GetSuiteDefinition();
        Equal(15, suite.Count);
        var item13 = suite.Single(i => i.ItemId == "eval-13-guided-cad-edit");
        Must(item13.Cases.Any(c => c.ExpectedRawResponse.Contains("\"SetChordDimension\"", StringComparison.Ordinal)),
            "eval-13-guided-cad-edit must include a SetChordDimension case");
        foreach (var c in item13.Cases)
            Must(AssistantEvalSuite.ScoreCaseResponse(c, c.ExpectedRawResponse).Passed, $"eval-13 case {c.CaseId} failed self-check");

        // 4. GuidedAssistantCompiler compiles the 4-op draft to Certified geometry with 30.0 mm corner tip chord (rounded corners carve flat tip edge below 30 mm) and Stated diff badge.
        var preview = GuidedAssistantCompiler.Preview(r1.Source, r1.AcceptedId, validated.GeometryEdit);
        Must(preview.Succeeded && preview.CandidateSourceBytes is not null, $"GuidedAssistantCompiler failed: {preview.ErrorCode} {preview.ErrorMessage}");
        var candParsed = FoilSource.Parse(preview.CandidateSourceBytes!);
        Equal(GeometryStatus.Certified, Geometry.Assess(candParsed).Status);
        double cornerTipMm = TipCornerMath.CornerChordMeters(candParsed.Definition!) * 1000.0;
        double flatTipMm = GuidedEditCompiler.TipFlatEdgeMeters(preview.CandidateSourceBytes!) * 1000.0;
        Must(Math.Abs(cornerTipMm - 30.0) < 0.25 && flatTipMm < cornerTipMm,
            $"Expected 30.0 mm planform corner tip chord with rounded corner blend (flat < 30 mm), got corner={cornerTipMm:F2} mm, flat={flatTipMm:F2} mm");
        var tipRow = preview.DiffRows.Single(r => r.Field == "Tip chord (flat edge)");
        Equal(GuidedDiffBadge.Stated, tipRow.Badge);

        // 5. English-clause-ordered multi-op BYOK proposal [SetChordDimension, SetTipCornerShape, AdjustRailSweep]
        //    is canonicalized by GuidedAssistantCompiler into 4-stage order without sweep chord collapse or DSL-LOCK (HOLD-4b).
        string englishOrderJson = $$"""
            {
              "kind": "geometry-edit",
              "baseAcceptedId": "{{r1.AcceptedId}}",
              "edits": [
                { "op": "SetChordDimension", "chord": "tip-chord", "targetMm": 30.0 },
                { "op": "SetTipCornerShape", "shape": "radius" },
                { "op": "AdjustRailSweep", "rail": "leading", "sweepDeltaDeg": 2.5 }
              ],
              "provenance": [
                { "fieldName": "edits[0]", "tag": "Stated", "valueDisplay": "30.0 mm tip chord", "reason": "English clause order" }
              ]
            }
            """;
        var englishValidated = AssistantValidators.ValidateResponse(englishOrderJson, input);
        var englishPreview = GuidedAssistantCompiler.Preview(r1.Source, r1.AcceptedId, englishValidated.GeometryEdit!);
        Must(englishPreview.Succeeded && englishPreview.CandidateSourceBytes is not null,
            $"English-ordered multi-op proposal failed: {englishPreview.ErrorCode} {englishPreview.ErrorMessage}");
        var englishParsed = FoilSource.Parse(englishPreview.CandidateSourceBytes!);
        Equal(GeometryStatus.Certified, Geometry.Assess(englishParsed).Status);
        double englishCornerMm = TipCornerMath.CornerChordMeters(englishParsed.Definition!) * 1000.0;
        Must(Math.Abs(englishCornerMm - 30.0) < 0.25,
            $"Expected canonicalized English-ordered BYOK proposal to preserve 30.0 mm corner tip chord, got {englishCornerMm:F2} mm");
    }

    private static void TestSolveWaterFlags()
    {
        var accepted = StudioSlashCommandParser.Parse("/solve confirm --water fresh --water-temp 20 --depth 45cm");
        Must(accepted.Command is StudioSlashCommand.Solve { Action: "confirm", Fresh: true, WaterTempC: 20, DepthMeters: 0.45 },
            "the shared parser accepts water, Celsius and length: " + accepted.ErrorMessage);
        foreach (string flag in new[] { "--water brackish", "--water-temp NaN", "--water-temp warm", "--depth 0cm", "--depth deep" })
        {
            var parsed = StudioSlashCommandParser.Parse("/solve confirm " + flag);
            Must(!parsed.IsValid && parsed.ErrorCode == StudioSlashCommandParser.RangeErrorCode &&
                parsed.ErrorMessage!.StartsWith(flag.Split(' ')[0], StringComparison.Ordinal), $"{flag} is refused by name: {parsed.ErrorMessage}");
        }
        foreach (string flag in new[] { "--water", "--water-temp", "--depth" })
            Must(!StudioSlashCommandParser.Parse("/solve " + flag).IsValid, $"missing value after {flag}");
        Must(StudioSlashCommandParser.Parse("/solve --bogus 1").ErrorMessage!.Contains("Unknown /solve option", StringComparison.Ordinal), "another flag is still unknown");
    }

    private static void TestSlashCommandAstAuthoritativePerturbation()
    {
        // Discover every concrete StudioSlashCommand subtype and every public parameter property (excluding RawCommand/EqualityContract).
        var subtypes = typeof(StudioSlashCommand).Assembly.GetTypes()
            .Where(t => !t.IsAbstract && typeof(StudioSlashCommand).IsAssignableFrom(t))
            .OrderBy(t => t.Name, StringComparer.Ordinal)
            .ToArray();
        var discoveredKeys = new List<string>();
        foreach (var st in subtypes)
        {
            var props = st.GetProperties(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.DeclaredOnly)
                .Where(p => p.Name is not ("RawCommand" or "EqualityContract"))
                .OrderBy(p => p.Name, StringComparer.Ordinal)
                .ToArray();
            if (props.Length == 0)
                discoveredKeys.Add(st.Name);
            else
                foreach (var p in props)
                    discoveredKeys.Add($"{st.Name}.{p.Name}");
        }

        static AuthoringSession SeededSession(string seedCmd = "/seed wingfoil-freeride --max-span 920mm --area 820cm2 --rider-kg 88 --acknowledge-flagged")
        {
            var s = new AuthoringSession();
            var res = StudioEditExecutor.ExecuteCommand(s, StudioSlashCommandParser.Parse(seedCmd).Command!);
            Must(res.Succeeded, $"Fixture seed failed: {res.ReceiptLine}");
            return s;
        }

        // View-owned fields (Solve.*, Flow.Field) whose primary authoritative state is StudioWorkspaceView/StudioOrchestrator
        // are proven in StudioDesktopTests.StudioDesktop_SlashCommandAst_EveryAstFieldPerturbsAuthoritativeStudioState
        // and cross-checked here at the AST/StudioOrchestrator level so zero field can ever hide in Core either.
        var perturbations = new Dictionary<string, Action>(StringComparer.Ordinal)
        {
            ["Seed.PresetOrPurpose"] = () =>
            {
                using var a = SeededSession("/seed wingfoil-surf --acknowledge-flagged");
                using var b = SeededSession("/seed wingfoil-race --acknowledge-flagged");
                Must(a.Snapshot().SurfaceHash != b.Snapshot().SurfaceHash, "Seed.PresetOrPurpose did not perturb SurfaceHash");
            },
            ["Seed.MaxSpanMeters"] = () =>
            {
                using var a = SeededSession("/seed wingfoil-freeride --max-span 840mm --acknowledge-flagged");
                using var b = SeededSession("/seed wingfoil-freeride --max-span 960mm --acknowledge-flagged");
                Must(Math.Abs(WingEstimates.From(a.Snapshot().Source, "a", 0).SpanMeters - WingEstimates.From(b.Snapshot().Source, "b", 0).SpanMeters) > 0.05,
                    "Seed.MaxSpanMeters did not perturb SpanMeters");
            },
            ["Seed.TargetAreaSquareMeters"] = () =>
            {
                using var a = SeededSession("/seed wingfoil-freeride --area 700cm2 --acknowledge-flagged");
                using var b = SeededSession("/seed wingfoil-freeride --area 940cm2 --acknowledge-flagged");
                Must(Math.Abs(WingEstimates.From(a.Snapshot().Source, "a", 0).AreaSquareMeters - WingEstimates.From(b.Snapshot().Source, "b", 0).AreaSquareMeters) > 0.01,
                    "Seed.TargetAreaSquareMeters did not perturb AreaSquareMeters");
            },
            ["Seed.TargetAspectRatio"] = () =>
            {
                using var a = SeededSession("/seed wingfoil-freeride --ar 7.4 --acknowledge-flagged");
                using var b = SeededSession("/seed wingfoil-freeride --ar 10.6 --acknowledge-flagged");
                Must(Math.Abs(WingEstimates.From(a.Snapshot().Source, "a", 0).AspectRatio - WingEstimates.From(b.Snapshot().Source, "b", 0).AspectRatio) > 1.0,
                    "Seed.TargetAspectRatio did not perturb AspectRatio");
            },
            ["Seed.Taper"] = () =>
            {
                using var a = SeededSession("/seed wingfoil-freeride --taper 0.24 --acknowledge-flagged");
                using var b = SeededSession("/seed wingfoil-freeride --taper 0.48 --acknowledge-flagged");
                Must(a.Snapshot().SurfaceHash != b.Snapshot().SurfaceHash, "Seed.Taper did not perturb SurfaceHash");
            },
            ["Seed.RootChordMeters"] = () =>
            {
                using var a = SeededSession("/seed wingfoil-freeride --root-chord 130mm --acknowledge-flagged");
                using var b = SeededSession("/seed wingfoil-freeride --root-chord 150mm --acknowledge-flagged");
                Must(Math.Abs(WingEstimates.From(b.Snapshot().Source, "b", 0).RootChordMeters - WingEstimates.From(a.Snapshot().Source, "a", 0).RootChordMeters - 0.020) < 0.0001, "Seed.RootChordMeters did not reach the root chord");
            },
            ["Seed.RootChordIsTarget"] = () =>
            {
                using var a = SeededSession("/seed wingfoil-freeride --max-chord 190mm --acknowledge-flagged");
                using var b = SeededSession("/seed wingfoil-freeride --root-chord 190mm --acknowledge-flagged");
                Must(WingEstimates.From(a.Snapshot().Source, "a", 0).RootChordMeters < 0.185 && Math.Abs(WingEstimates.From(b.Snapshot().Source, "b", 0).RootChordMeters - 0.190) < 0.0001, "Seed.RootChordIsTarget: a ceiling stays above the chord and a target is met");
            },
            ["Seed.RoundTipLeading"] = () =>
            {
                using var a = SeededSession("/seed wingfoil-freeride  --acknowledge-flagged");
                using var b = SeededSession("/seed wingfoil-freeride --tip-round leading --acknowledge-flagged");
                Must(TipCornerState.Of(a.Snapshot().Source)!.LeadingRadiusMeters is not > 0 && TipCornerState.Of(b.Snapshot().Source)!.LeadingRadiusMeters > 0 && TipCornerState.Of(b.Snapshot().Source)!.TrailingRadiusMeters is not > 0, "Seed.RoundTipLeading did not round its own edge alone");
            },
            ["Seed.RoundTipTrailing"] = () =>
            {
                using var a = SeededSession("/seed wingfoil-freeride  --acknowledge-flagged");
                using var b = SeededSession("/seed wingfoil-freeride --tip-round trailing --acknowledge-flagged");
                Must(TipCornerState.Of(a.Snapshot().Source)!.TrailingRadiusMeters is not > 0 && TipCornerState.Of(b.Snapshot().Source)!.TrailingRadiusMeters > 0 && TipCornerState.Of(b.Snapshot().Source)!.LeadingRadiusMeters is not > 0, "Seed.RoundTipTrailing did not round its own edge alone");
            },
            ["Seed.CornerLeMeters"] = () =>
            {
                using var a = SeededSession("/seed wingfoil-freeride --tip-le 2mm --acknowledge-flagged");
                using var b = SeededSession("/seed wingfoil-freeride --tip-le 3mm --acknowledge-flagged");
                Must(Math.Abs(TipCornerState.Of(b.Snapshot().Source)!.LeadingRadiusMeters.GetValueOrDefault() - TipCornerState.Of(a.Snapshot().Source)!.LeadingRadiusMeters.GetValueOrDefault() - 0.001) < 0.0001, "Seed.CornerLeMeters did not reach the radius");
            },
            ["Seed.CornerTeMeters"] = () =>
            {
                using var a = SeededSession("/seed wingfoil-freeride --tip-te 2mm --acknowledge-flagged");
                using var b = SeededSession("/seed wingfoil-freeride --tip-te 3mm --acknowledge-flagged");
                Must(Math.Abs(TipCornerState.Of(b.Snapshot().Source)!.TrailingRadiusMeters.GetValueOrDefault() - TipCornerState.Of(a.Snapshot().Source)!.TrailingRadiusMeters.GetValueOrDefault() - 0.001) < 0.0001, "Seed.CornerTeMeters did not reach the radius");
            },
            ["Seed.RootThicknessRatio"] = () =>
            {
                using var a = SeededSession("/seed wingfoil-freeride --tc 9.5% --acknowledge-flagged");
                using var b = SeededSession("/seed wingfoil-freeride --tc 12.8% --acknowledge-flagged");
                Must(a.Snapshot().SurfaceHash != b.Snapshot().SurfaceHash, "Seed.RootThicknessRatio did not perturb SurfaceHash");
            },
            ["Seed.RiderMassKg"] = () =>
            {
                using var a = SeededSession("/seed wingfoil-freeride --rider-kg 68 --acknowledge-flagged");
                using var b = SeededSession("/seed wingfoil-freeride --rider-kg 104 --acknowledge-flagged");
                Must(Math.Abs(a.Envelope().Setup!.GoalStates[^1].SystemMassKg - b.Envelope().Setup!.GoalStates[^1].SystemMassKg) > 20.0,
                    "Seed.RiderMassKg did not perturb Envelope.Setup.GoalStates.SystemMassKg");
            },
            ["Seed.AcknowledgeFlagged"] = () =>
            {
                using var a = new AuthoringSession();
                using var b = new AuthoringSession();
                var unack = StudioEditExecutor.ExecuteCommand(a, StudioSlashCommandParser.Parse("/seed surf").Command!);
                var ack = StudioEditExecutor.ExecuteCommand(b, StudioSlashCommandParser.Parse("/seed surf --acknowledge-flagged").Command!);
                Must(!unack.Succeeded && ack.Succeeded && b.CurrentAcceptedId is not null,
                    "Seed.AcknowledgeFlagged did not perturb flagged preset admission");
            },
            ["Edit.Target"] = () =>
            {
                using var a = SeededSession();
                using var b = SeededSession();
                StudioEditExecutor.ExecuteCommand(a, StudioSlashCommandParser.Parse("/edit tip-chord 32mm").Command!);
                StudioEditExecutor.ExecuteCommand(b, StudioSlashCommandParser.Parse("/edit root-chord 132mm").Command!);
                Must(a.Snapshot().SurfaceHash != b.Snapshot().SurfaceHash, "Edit.Target did not perturb SurfaceHash");
            },
            ["Edit.Value"] = () =>
            {
                using var a = SeededSession();
                using var b = SeededSession();
                StudioEditExecutor.ExecuteCommand(a, StudioSlashCommandParser.Parse("/edit tip-chord 28mm").Command!);
                StudioEditExecutor.ExecuteCommand(b, StudioSlashCommandParser.Parse("/edit tip-chord 36mm").Command!);
                Must(a.Snapshot().SurfaceHash != b.Snapshot().SurfaceHash, "Edit.Value did not perturb SurfaceHash");
            },
            ["Edit.Unit"] = () =>
            {
                using var a = SeededSession();
                using var b = SeededSession();
                StudioEditExecutor.ExecuteCommand(a, StudioSlashCommandParser.Parse("/edit area 850cm2").Command!);
                StudioEditExecutor.ExecuteCommand(b, StudioSlashCommandParser.Parse("/edit area 0.092m2").Command!);
                Must(a.Snapshot().SurfaceHash != b.Snapshot().SurfaceHash, "Edit.Unit did not perturb SurfaceHash");
            },
            ["Edit.IsDelta"] = () =>
            {
                using var a = SeededSession();
                using var b = SeededSession();
                StudioEditExecutor.ExecuteCommand(a, StudioSlashCommandParser.Parse("/edit span 880mm").Command!);
                StudioEditExecutor.ExecuteCommand(b, StudioSlashCommandParser.Parse("/edit span +30mm").Command!);
                Must(a.Snapshot().SurfaceHash != b.Snapshot().SurfaceHash, "Edit.IsDelta did not perturb SurfaceHash");
            },
            ["Edit.Rail"] = () =>
            {
                using var a = SeededSession();
                using var b = SeededSession();
                StudioEditExecutor.ExecuteCommand(a, StudioSlashCommandParser.Parse("/edit tip 9mm --rail leading").Command!);
                StudioEditExecutor.ExecuteCommand(b, StudioSlashCommandParser.Parse("/edit tip 9mm --rail trailing").Command!);
                var da = FoilSource.Parse(a.Snapshot().Source).Definition!.Corners;
                var db = FoilSource.Parse(b.Snapshot().Source).Definition!.Corners;
                Must(da.Leading != db.Leading && da.Trailing != db.Trailing, "Edit.Rail did not perturb distinct rail corner radii");
            },
            ["Edit.SweepDeltaDeg"] = () =>
            {
                using var a = SeededSession();
                using var b = SeededSession();
                StudioEditExecutor.ExecuteCommand(a, StudioSlashCommandParser.Parse("/edit tip 8mm --rail leading --sweep +1.5deg").Command!);
                StudioEditExecutor.ExecuteCommand(b, StudioSlashCommandParser.Parse("/edit tip 8mm --rail leading --sweep +4.5deg").Command!);
                Must(a.Snapshot().SurfaceHash != b.Snapshot().SurfaceHash, "Edit.SweepDeltaDeg did not perturb SurfaceHash");
            },
            ["Edit.TipShape"] = () =>
            {
                using var a = SeededSession();
                using var b = SeededSession();
                StudioEditExecutor.ExecuteCommand(a, StudioSlashCommandParser.Parse("/edit tip radius").Command!);
                StudioEditExecutor.ExecuteCommand(b, StudioSlashCommandParser.Parse("/edit tip round").Command!);
                Must(a.Snapshot().SurfaceHash != b.Snapshot().SurfaceHash, "Edit.TipShape did not perturb SurfaceHash");
            },
            ["Edit.StraightenFactor"] = () =>
            {
                using var a = SeededSession();
                using var b = SeededSession();
                StudioEditExecutor.ExecuteCommand(a, StudioSlashCommandParser.Parse("/edit straighten 20% --rail trailing").Command!);
                StudioEditExecutor.ExecuteCommand(b, StudioSlashCommandParser.Parse("/edit straighten 95% --rail trailing").Command!);
                Must(a.Snapshot().SurfaceHash != b.Snapshot().SurfaceHash, "Edit.StraightenFactor did not perturb SurfaceHash");
            },
            ["Tweak.Target"] = () =>
            {
                using var a = SeededSession();
                using var b = SeededSession();
                StudioEditExecutor.ExecuteCommand(a, StudioSlashCommandParser.Parse("/tweak tip-chord 32mm").Command!);
                StudioEditExecutor.ExecuteCommand(b, StudioSlashCommandParser.Parse("/tweak washout -0.8deg").Command!);
                Must(a.Snapshot().SurfaceHash != b.Snapshot().SurfaceHash, "Tweak.Target did not perturb SurfaceHash");
            },
            ["Tweak.Value"] = () =>
            {
                using var a = SeededSession();
                using var b = SeededSession();
                StudioEditExecutor.ExecuteCommand(a, StudioSlashCommandParser.Parse("/tweak washout -0.5deg").Command!);
                StudioEditExecutor.ExecuteCommand(b, StudioSlashCommandParser.Parse("/tweak washout -1.5deg").Command!);
                Must(a.Snapshot().SurfaceHash != b.Snapshot().SurfaceHash, "Tweak.Value did not perturb SurfaceHash");
            },
            ["Tweak.Unit"] = () =>
            {
                using var a = SeededSession();
                using var b = SeededSession();
                StudioEditExecutor.ExecuteCommand(a, StudioSlashCommandParser.Parse("/tweak span 880mm").Command!);
                StudioEditExecutor.ExecuteCommand(b, StudioSlashCommandParser.Parse("/tweak span 0.94m").Command!);
                Must(a.Snapshot().SurfaceHash != b.Snapshot().SurfaceHash, "Tweak.Unit did not perturb SurfaceHash");
            },
            ["Tweak.IsDelta"] = () =>
            {
                using var a = SeededSession();
                using var b = SeededSession();
                StudioEditExecutor.ExecuteCommand(a, StudioSlashCommandParser.Parse("/tweak tc 10.5%").Command!);
                StudioEditExecutor.ExecuteCommand(b, StudioSlashCommandParser.Parse("/tweak tc +0.8%").Command!);
                Must(a.Snapshot().SurfaceHash != b.Snapshot().SurfaceHash, "Tweak.IsDelta did not perturb SurfaceHash");
            },
            ["Tweak.Rail"] = () =>
            {
                using var a = SeededSession();
                using var b = SeededSession();
                StudioEditExecutor.ExecuteCommand(a, StudioSlashCommandParser.Parse("/tweak sweep +2deg --rail leading").Command!);
                StudioEditExecutor.ExecuteCommand(b, StudioSlashCommandParser.Parse("/tweak sweep +2deg --rail trailing").Command!);
                Must(a.Snapshot().SurfaceHash != b.Snapshot().SurfaceHash, "Tweak.Rail did not perturb SurfaceHash");
            },
            ["Tweak.TipShape"] = () =>
            {
                using var a = SeededSession();
                using var b = SeededSession();
                StudioEditExecutor.ExecuteCommand(a, StudioSlashCommandParser.Parse("/tweak tip radius").Command!);
                StudioEditExecutor.ExecuteCommand(b, StudioSlashCommandParser.Parse("/tweak tip round").Command!);
                Must(a.Snapshot().SurfaceHash != b.Snapshot().SurfaceHash, "Tweak.TipShape did not perturb SurfaceHash");
            },
            ["Tweak.SweepDeltaDeg"] = () =>
            {
                using var a = SeededSession();
                using var b = SeededSession();
                StudioEditExecutor.ExecuteCommand(a, StudioSlashCommandParser.Parse("/tweak tip 8mm --rail leading --sweep +1deg").Command!);
                StudioEditExecutor.ExecuteCommand(b, StudioSlashCommandParser.Parse("/tweak tip 8mm --rail leading --sweep +4deg").Command!);
                Must(a.Snapshot().SurfaceHash != b.Snapshot().SurfaceHash, "Tweak.SweepDeltaDeg did not perturb SurfaceHash");
            },
            ["Tweak.StraightenFactor"] = () =>
            {
                using var a = SeededSession();
                using var b = SeededSession();
                StudioEditExecutor.ExecuteCommand(a, StudioSlashCommandParser.Parse("/tweak straighten 25% --rail trailing").Command!);
                StudioEditExecutor.ExecuteCommand(b, StudioSlashCommandParser.Parse("/tweak straighten 90% --rail trailing").Command!);
                Must(a.Snapshot().SurfaceHash != b.Snapshot().SurfaceHash, "Tweak.StraightenFactor did not perturb SurfaceHash");
            },
            ["Revert"] = () =>
            {
                using var s = SeededSession();
                string h1 = s.Snapshot().SurfaceHash;
                StudioEditExecutor.ExecuteCommand(s, StudioSlashCommandParser.Parse("/edit washout -1deg").Command!);
                Must(s.Snapshot().SurfaceHash != h1, "Precondition edit must change SurfaceHash");
                StudioEditExecutor.ExecuteCommand(s, StudioSlashCommandParser.Parse("/undo").Command!);
                Equal(h1, s.Snapshot().SurfaceHash);
            },
            ["Slice.Eta"] = () =>
            {
                using var s = SeededSession();
                var o1 = StudioEditExecutor.ExecuteCommand(s, StudioSlashCommandParser.Parse("/slice 0.25").Command!);
                var o2 = StudioEditExecutor.ExecuteCommand(s, StudioSlashCommandParser.Parse("/slice 0.75").Command!);
                Must(o1.RequestedSliceEta == 0.25 && o2.RequestedSliceEta == 0.75, "Slice.Eta did not perturb RequestedSliceEta");
            },
            ["Flow.Field"] = () =>
            {
                using var s = SeededSession();
                var o1 = StudioEditExecutor.ExecuteCommand(s, StudioSlashCommandParser.Parse("/flow cp").Command!);
                var o2 = StudioEditExecutor.ExecuteCommand(s, StudioSlashCommandParser.Parse("/flow yplus").Command!);
                Must(o1.RequestedFlowField == "cp" && o2.RequestedFlowField == "yplus", "Flow.Field did not perturb RequestedFlowField");
            },
            ["Flow.SliceEta"] = () =>
            {
                using var s = SeededSession();
                var o1 = StudioEditExecutor.ExecuteCommand(s, StudioSlashCommandParser.Parse("/flow shear --eta 0.30").Command!);
                var o2 = StudioEditExecutor.ExecuteCommand(s, StudioSlashCommandParser.Parse("/flow shear --eta 0.80").Command!);
                Must(o1.RequestedSliceEta == 0.30 && o2.RequestedSliceEta == 0.80, "Flow.SliceEta did not perturb RequestedSliceEta");
            },
            ["Flow.TableView"] = () =>
            {
                using var s = SeededSession();
                var o1 = StudioEditExecutor.ExecuteCommand(s, StudioSlashCommandParser.Parse("/flow cp").Command!);
                var o2 = StudioEditExecutor.ExecuteCommand(s, StudioSlashCommandParser.Parse("/flow cp --table").Command!);
                Must(o1.RequestedLens != o2.RequestedLens, "Flow.TableView did not perturb RequestedLens in Core");
            },
            ["Solve.Action"] = () =>
            {
                var c1 = (StudioSlashCommand.Solve)StudioSlashCommandParser.Parse("/solve").Command!;
                var c2 = (StudioSlashCommand.Solve)StudioSlashCommandParser.Parse("/solve status").Command!;
                Must(c1.Action == "prepare" && c2.Action == "status", $"Solve.Action parse mismatch: got '{c1.Action}' and '{c2.Action}'");
            },
            ["Solve.PointCount"] = () =>
            {
                var c1 = (StudioSlashCommand.Solve)StudioSlashCommandParser.Parse("/solve --points 1").Command!;
                var c2 = (StudioSlashCommand.Solve)StudioSlashCommandParser.Parse("/solve --points 3").Command!;
                Must(c1.PointCount == 1 && c2.PointCount == 3, "Solve.PointCount parse mismatch");
            },
            ["Solve.PressureArm"] = () =>
            {
                var c1 = (StudioSlashCommand.Solve)StudioSlashCommandParser.Parse("/solve --arm cpu").Command!;
                var c2 = (StudioSlashCommand.Solve)StudioSlashCommandParser.Parse("/solve --arm gpu").Command!;
                Must(c1.PressureArm == "cpu_gamg" && c2.PressureArm == "gpu_petsc4foam", "Solve.PressureArm parse mismatch");
            },
            ["Solve.Experiment"] = () =>
            {
                var c1 = (StudioSlashCommand.Solve)StudioSlashCommandParser.Parse("/solve").Command!;
                var c2 = (StudioSlashCommand.Solve)StudioSlashCommandParser.Parse("/solve --experiment --points 2").Command!;
                Must(!c1.Experiment && c2.Experiment && c2.PointCount == 2, "Solve.Experiment parse mismatch: the flag takes no value");
            },
            ["Solve.Points"] = () =>
            {
                var c1 = (StudioSlashCommand.Solve)StudioSlashCommandParser.Parse("/solve --points 15kn@3deg").Command!;
                var c2 = (StudioSlashCommand.Solve)StudioSlashCommandParser.Parse("/solve --points 15kn@3deg,7m/s@90kg,22kn@400N").Command!;
                Must(c1.Points is [{ Speed: { Value: 15, Unit: "kn" }, TrimKind: "fixed_alpha", Trim.Value: 3 }] && c1.PointCount == 1, "Solve.Points one point");
                Must(c2.Points is [_, { Speed: { Value: 7, Unit: "m/s" }, TrimKind: "hold_load", Trim: { Value: 90, Unit: "kg" } }, { Trim.Unit: "N" }] && c2.PointCount == 3,
                    "Solve.Points three stated points");
                foreach (string bad in new[] { "/solve --points 15kn", "/solve --points 15kn@3deg,16kn@3deg,17kn@3deg,18kn@3deg", "/solve --points 4" })
                    Must(!StudioSlashCommandParser.Parse(bad).IsValid, "refused: " + bad);
            },
            ["Solve.Fresh"] = () =>
            {
                Must(StudioSlashCommandParser.Parse("/solve --water fresh").Command is StudioSlashCommand.Solve { Fresh: true } &&
                    StudioSlashCommandParser.Parse("/solve --water salt").Command is StudioSlashCommand.Solve { Fresh: false }, "Solve.Fresh parse mismatch");
            },
            ["Solve.WaterTempC"] = () =>
            {
                Must(StudioSlashCommandParser.Parse("/solve --water-temp 0").Command is StudioSlashCommand.Solve { WaterTempC: 0, Fresh: null } &&
                    StudioSlashCommandParser.Parse("/solve --water-temp 18.5").Command is StudioSlashCommand.Solve { WaterTempC: 18.5, Fresh: null }, "Solve.WaterTempC parse mismatch");
            },
            ["Solve.DepthMeters"] = () =>
            {
                Must(StudioSlashCommandParser.Parse("/solve --depth 45cm").Command is StudioSlashCommand.Solve { DepthMeters: 0.45 } &&
                    StudioSlashCommandParser.Parse("/solve --depth 800mm").Command is StudioSlashCommand.Solve { DepthMeters: 0.8 }, "Solve.DepthMeters parse mismatch");
            },
            ["Solve.StopOnFail"] = () =>
            {
                // Item 25: a sweep goes on past a point that does not converge unless told to stop; the flag belongs to /solve sweep only.
                var c1 = (StudioSlashCommand.Solve)StudioSlashCommandParser.Parse("/solve sweep --speeds 10,15 --angle 3deg").Command!;
                var c2 = (StudioSlashCommand.Solve)StudioSlashCommandParser.Parse("/solve sweep --speeds 10,15 --angle 3deg --on-fail stop").Command!;
                var c3 = (StudioSlashCommand.Solve)StudioSlashCommandParser.Parse("/solve sweep --speeds 10,15 --angle 3deg --on-fail next").Command!;
                Must(!c1.StopOnFail && c2.StopOnFail && !c3.StopOnFail, "Solve.StopOnFail parse mismatch");
                Must(!StudioSlashCommandParser.Parse("/solve --on-fail stop").IsValid, "refused: --on-fail without sweep");
            },
            ["Compare.BaseRevision"] = () =>
            {
                using var s = SeededSession();
                var ok = StudioEditExecutor.ExecuteCommand(s, StudioSlashCommandParser.Parse("/compare r1 r1").Command!);
                var bad = StudioEditExecutor.ExecuteCommand(s, StudioSlashCommandParser.Parse("/compare r99 r1").Command!);
                Must(ok.Succeeded && !bad.Succeeded, "Compare.BaseRevision must validate against session history");
            },
            ["Compare.ComparedRevision"] = () =>
            {
                using var s = SeededSession();
                StudioEditExecutor.ExecuteCommand(s, StudioSlashCommandParser.Parse("/edit washout -1deg").Command!);
                var cmpR1 = StudioEditExecutor.ExecuteCommand(s, StudioSlashCommandParser.Parse("/compare r1 r1").Command!);
                var cmpR2 = StudioEditExecutor.ExecuteCommand(s, StudioSlashCommandParser.Parse("/compare r1 r2").Command!);
                var bad = StudioEditExecutor.ExecuteCommand(s, StudioSlashCommandParser.Parse("/compare r1 r99").Command!);
                Must(cmpR1.Succeeded && cmpR2.Succeeded && !bad.Succeeded &&
                     cmpR1.AcceptedId != cmpR2.AcceptedId &&
                     cmpR2.SurfaceHash == s.Snapshot().SurfaceHash,
                    "Compare.ComparedRevision must validate against session history and emit true 3D SurfaceHash");
            },
            ["Explain.Topic"] = () =>
            {
                using var s = SeededSession();
                var sec = StudioEditExecutor.ExecuteCommand(s, StudioSlashCommandParser.Parse("/explain the foil section choice").Command!);
                var plan = StudioEditExecutor.ExecuteCommand(s, StudioSlashCommandParser.Parse("/explain planform").Command!);
                Must(sec.Succeeded && plan.Succeeded && sec.ReceiptLine != plan.ReceiptLine &&
                     sec.ReceiptLine.Contains("camber", StringComparison.OrdinalIgnoreCase) &&
                     plan.ReceiptLine.Contains("taper", StringComparison.OrdinalIgnoreCase),
                    "Explain.Topic must perturb authoritative StudioExplainBuilder section vs planform analysis");
            },
            ["Explain.ForceOffline"] = () =>
            {
                using var s = SeededSession();
                var ai = StudioEditExecutor.ExecuteCommand(s, StudioSlashCommandParser.Parse("/explain section").Command!);
                var off = StudioEditExecutor.ExecuteCommand(s, StudioSlashCommandParser.Parse("/explain section --offline").Command!);
                Must(ai.Succeeded && off.Succeeded && ai.CommandKind == "explain" && off.CommandKind == "explain-offline",
                    "Explain.ForceOffline must perturb StudioCommandOutcome.CommandKind ('explain' vs 'explain-offline')");
            },
            ["Analyze.FocusText"] = () => Must(StudioSlashCommandParser.Parse("/analyze speed").Command is
                StudioSlashCommand.Analyze { FocusText: "speed" }, "Preserve the analysis request"),
            ["Analyze.OpenGrill"] = () => Must(StudioSlashCommandParser.Parse("/analyze").Command is
                StudioSlashCommand.Analyze { OpenGrill: true }, "Analysis opens the walkthrough"),
            ["Grill"] = () => Must(StudioSlashCommandParser.Parse("/grill").Command is StudioSlashCommand.Grill,
                "Direct walkthrough"),
            ["Session.Action"] = () => Must(StudioSlashCommandParser.Parse("/session new").Command is
                StudioSlashCommand.Session { Action: "new" }, "Create a clean session"),
            ["Session.Title"] = () => Must(StudioSlashCommandParser.Parse("/session Maui surf").Command is
                StudioSlashCommand.Session { Title: "Maui surf" }, "Preserve the title"),
            ["Audit.Filter"] = () => Must(StudioSlashCommandParser.Parse("/history").Command is
                StudioSlashCommand.Audit { Filter: "history" }, "History uses the project session"),
            ["Audit.Value"] = () => Must(StudioSlashCommandParser.Parse("/audit tail 7").Command is
                StudioSlashCommand.Audit { Value: "7" } && !StudioSlashCommandParser.Parse("/audit tail -1").IsValid,
                "Audit tail must be positive"),
            ["Wing.Subcommand"] = () =>
            {
                var h = (StudioSlashCommand.Wing)StudioSlashCommandParser.Parse("/wing help").Command!;
                var b = (StudioSlashCommand.Wing)StudioSlashCommandParser.Parse("/wing brief").Command!;
                Must(h.Subcommand == "help" && b.Subcommand == "brief" && h.Subcommand != b.Subcommand,
                    "Wing.Subcommand must distinguish subcommands");
            },
            ["Wing.Brief"] = () =>
            {
                var a = (StudioSlashCommand.Wing)StudioSlashCommandParser.Parse("/wing brief --discipline downwind --mass-kg 85 --speeds-kn 9.5,14,19.5").Command!;
                var b = (StudioSlashCommand.Wing)StudioSlashCommandParser.Parse("/wing brief --discipline surf --mass-kg 90 --speeds-kn 8,12,16").Command!;
                Must(a.Brief is not null && b.Brief is not null && a.Brief.Discipline != b.Brief.Discipline && a.Brief.MassKg != b.Brief.MassKg,
                    "Wing.Brief must carry distinct brief overrides");
            },
            ["Wing.Candidates"] = () =>
            {
                var a = (StudioSlashCommand.Wing)StudioSlashCommandParser.Parse("/wing strategize --candidates 2").Command!;
                var b = (StudioSlashCommand.Wing)StudioSlashCommandParser.Parse("/wing strategize --candidates 4").Command!;
                Must(a.Candidates == 2 && b.Candidates == 4, "Wing.Candidates must perturb candidate count");
            },
            ["Wing.Stations"] = () =>
            {
                var a = (StudioSlashCommand.Wing)StudioSlashCommandParser.Parse("/wing strategize --stations 3").Command!;
                var b = (StudioSlashCommand.Wing)StudioSlashCommandParser.Parse("/wing strategize --stations 4").Command!;
                Must(a.Stations == 3 && b.Stations == 4, "Wing.Stations must perturb station count");
            },
            ["Wing.RngSeed"] = () =>
            {
                var a = (StudioSlashCommand.Wing)StudioSlashCommandParser.Parse("/wing goal-seek --seed 7").Command!;
                var b = (StudioSlashCommand.Wing)StudioSlashCommandParser.Parse("/wing goal-seek --seed 42").Command!;
                Must(a.RngSeed == 7 && b.RngSeed == 42, "Wing.RngSeed must perturb seed");
            },
            ["Wing.MaxEvals"] = () =>
            {
                var a = (StudioSlashCommand.Wing)StudioSlashCommandParser.Parse("/wing goal-seek --budget 3").Command!;
                var b = (StudioSlashCommand.Wing)StudioSlashCommandParser.Parse("/wing goal-seek --max-evals 9").Command!;
                Must(a.MaxEvals == 3 && b.MaxEvals == 9, "Wing.MaxEvals must perturb evaluation budget");
            },
            ["Wing.WallBudgetSeconds"] = () =>
            {
                var a = (StudioSlashCommand.Wing)StudioSlashCommandParser.Parse("/wing goal-seek --wall-budget-s 30").Command!;
                var b = (StudioSlashCommand.Wing)StudioSlashCommandParser.Parse("/wing goal-seek --wall-budget-s 120").Command!;
                Must(a.WallBudgetSeconds == 30 && b.WallBudgetSeconds == 120, "Wing.WallBudgetSeconds must perturb wall budget");
            },
            ["Wing.UnfreezeThickness"] = () =>
            {
                var a = (StudioSlashCommand.Wing)StudioSlashCommandParser.Parse("/wing goal-seek").Command!;
                var b = (StudioSlashCommand.Wing)StudioSlashCommandParser.Parse("/wing goal-seek --unfreeze-thickness --max-deflection-pct 2.0").Command!;
                Must(!a.UnfreezeThickness && b.UnfreezeThickness, "Wing.UnfreezeThickness must perturb thickness unlock");
            },
            ["Solve.SquaredTipMillimetres"] = () =>
            {
                var a = (StudioSlashCommand.Solve)StudioSlashCommandParser.Parse("/solve confirm").Command!;
                var b = (StudioSlashCommand.Solve)StudioSlashCommandParser.Parse("/solve confirm --squared-tip 4.6").Command!;
                Must(a.SquaredTipMillimetres is null && b.SquaredTipMillimetres == 4.6, "Solve.SquaredTipMillimetres must carry the distance a person agreed to");
            },
            ["Wing.MaxDeflectionPercentSpan"] = () =>
            {
                var a = (StudioSlashCommand.Wing)StudioSlashCommandParser.Parse("/wing goal-seek --unfreeze-thickness --max-deflection-pct 1.5").Command!;
                var b = (StudioSlashCommand.Wing)StudioSlashCommandParser.Parse("/wing goal-seek --unfreeze-thickness --max-deflection-pct 2.5").Command!;
                Must(a.MaxDeflectionPercentSpan == 1.5 && b.MaxDeflectionPercentSpan == 2.5, "Wing.MaxDeflectionPercentSpan must perturb deflection ceiling");
            },
            ["Wing.LaminateId"] = () =>
            {
                var a = (StudioSlashCommand.Wing)StudioSlashCommandParser.Parse("/wing goal-seek --laminate ud-sm-carbon-135").Command!;
                var b = (StudioSlashCommand.Wing)StudioSlashCommandParser.Parse("/wing goal-seek --laminate ud-hm-carbon-175").Command!;
                Must(a.LaminateId == "ud-sm-carbon-135" && b.LaminateId == "ud-hm-carbon-175", "Wing.LaminateId must perturb laminate selection");
            },
            ["Wing.StructuredOnly"] = () =>
            {
                var a = (StudioSlashCommand.Wing)StudioSlashCommandParser.Parse("/wing run").Command!;
                var b = (StudioSlashCommand.Wing)StudioSlashCommandParser.Parse("/wing run --structured-only").Command!;
                Must(!a.StructuredOnly && b.StructuredOnly, "Wing.StructuredOnly must perturb the person's choice of mode");
            },
            ["Wing.PromoteSlug"] = () =>
            {
                var a = (StudioSlashCommand.Wing)StudioSlashCommandParser.Parse("/wing promote elliptical-gull-glide").Command!;
                var b = (StudioSlashCommand.Wing)StudioSlashCommandParser.Parse("/wing promote bell-gull-endurance").Command!;
                Must(a.PromoteSlug == "elliptical-gull-glide" && b.PromoteSlug == "bell-gull-endurance", "Wing.PromoteSlug must perturb candidate slug");
            },
            ["Visualize.Action"] = () =>
            {
                var a = (StudioSlashCommand.Visualize)StudioSlashCommandParser.Parse("/visualize").Command!;
                var b = (StudioSlashCommand.Visualize)StudioSlashCommandParser.Parse("/visualize pause").Command!;
                Must(a.Action == "start" && b.Action == "pause", "Visualize.Action must distinguish start vs pause");
            },
            ["Visualize.SpeedKnots"] = () =>
            {
                var a = (StudioSlashCommand.Visualize)StudioSlashCommandParser.Parse("/visualize 14kn").Command!;
                var b = (StudioSlashCommand.Visualize)StudioSlashCommandParser.Parse("/visualize --speed 24").Command!;
                Must(a.SpeedKnots == 14.0 && b.SpeedKnots == 24.0, "Visualize.SpeedKnots must perturb speed");
            },
            ["Visualize.AlphaDeg"] = () =>
            {
                var a = (StudioSlashCommand.Visualize)StudioSlashCommandParser.Parse("/visualize 2.5deg").Command!;
                var b = (StudioSlashCommand.Visualize)StudioSlashCommandParser.Parse("/visualize --alpha 6.0").Command!;
                Must(a.AlphaDeg == 2.5 && b.AlphaDeg == 6.0, "Visualize.AlphaDeg must perturb angle of attack");
            },
            ["Visualize.Preset"] = () =>
            {
                var a = (StudioSlashCommand.Visualize)StudioSlashCommandParser.Parse("/visualize vortices").Command!;
                var b = (StudioSlashCommand.Visualize)StudioSlashCommandParser.Parse("/visualize --preset cavitation").Command!;
                Must(a.Preset == FlowVisualizationPreset.WingtipVortices && b.Preset == FlowVisualizationPreset.Cavitation,
                    "Visualize.Preset must perturb flow visualization preset");
            },
            ["Visualize.PitchDeg"] = () =>
            {
                var a = (StudioSlashCommand.Visualize)StudioSlashCommandParser.Parse("/visualize --pitch -2.5").Command!;
                var b = (StudioSlashCommand.Visualize)StudioSlashCommandParser.Parse("/visualize --pitch 4.0").Command!;
                Must(a.PitchDeg == -2.5 && b.PitchDeg == 4.0, "Visualize.PitchDeg must perturb pitch angle");
            },
            ["Visualize.YawDeg"] = () =>
            {
                var a = (StudioSlashCommand.Visualize)StudioSlashCommandParser.Parse("/visualize --yaw -6").Command!;
                var b = (StudioSlashCommand.Visualize)StudioSlashCommandParser.Parse("/visualize --yaw 8.5").Command!;
                Must(a.YawDeg == -6.0 && b.YawDeg == 8.5, "Visualize.YawDeg must perturb yaw/sideslip angle");
            },
            ["Visualize.SliceEta"] = () =>
            {
                var a = (StudioSlashCommand.Visualize)StudioSlashCommandParser.Parse("/visualize 2d --eta -0.40").Command!;
                var b = (StudioSlashCommand.Visualize)StudioSlashCommandParser.Parse("/visualize 2d --eta 0.65").Command!;
                Must(a.SliceEta == -0.40 && b.SliceEta == 0.65, "Visualize.SliceEta must perturb 2D slice spanwise eta");
            },
            ["Visualize.View2DSlice"] = () =>
            {
                var a = (StudioSlashCommand.Visualize)StudioSlashCommandParser.Parse("/visualize 2d").Command!;
                var b = (StudioSlashCommand.Visualize)StudioSlashCommandParser.Parse("/visualize 3d").Command!;
                Must(a.View2DSlice == true && b.View2DSlice == false, "Visualize.View2DSlice must distinguish 2D slice vs 3D tunnel view");
            }
        };

        var uncovered = discoveredKeys.Where(k => !perturbations.ContainsKey(k)).ToArray();
        Must(uncovered.Length == 0, $"Uncovered StudioSlashCommand AST field(s) (ACCEPTED-FIELD-NEVER-CONSUMED gate): {string.Join(", ", uncovered)}");
        var staleKeys = perturbations.Keys.Where(k => !discoveredKeys.Contains(k, StringComparer.Ordinal)).ToArray();
        Must(staleKeys.Length == 0, $"Stale perturbation key(s) not present on StudioSlashCommand AST: {string.Join(", ", staleKeys)}");

        foreach (var (key, check) in perturbations)
            check();
    }

    private static void TestSlashExplainTopicFocusAndCopyHygiene()
    {
        var bare = StudioSlashCommandParser.Parse("/explain");
        Must(bare.IsValid && bare.Command is not null, bare.ErrorMessage ?? "Expected /explain to parse");

        var sectionCmd = StudioSlashCommandParser.Parse("/explain the foil section choice");
        Must(sectionCmd.IsValid && sectionCmd.Command is not null, sectionCmd.ErrorMessage ?? "Expected '/explain the foil section choice' to parse");

        var offlinePlanform = StudioSlashCommandParser.Parse("/explain planform --offline");
        Must(offlinePlanform.IsValid && offlinePlanform.Command is not null, offlinePlanform.ErrorMessage ?? "Expected '/explain planform --offline' to parse");

        var badFlag = StudioSlashCommandParser.Parse("/explain section --bogus");
        Must(!badFlag.IsValid && badFlag.ErrorCode == StudioSlashCommandParser.SyntaxErrorCode,
            "Unknown --flag on /explain must fail closed with STU-CMD-SYNTAX");

        using var emptySession = new AuthoringSession();
        var emptyOut = StudioEditExecutor.ExecuteCommand(emptySession, sectionCmd.Command!);
        Must(!emptyOut.Succeeded && !emptyOut.MutatedGeometry && emptyOut.RefusalCode == "DOC-EMPTY",
            $"Expected DOC-EMPTY refusal on empty session /explain, got Succeeded={emptyOut.Succeeded}, Code={emptyOut.RefusalCode}");

        using var session = new AuthoringSession();
        session.Seed(new SetupSeedRequest("wingfoil-surf", AcknowledgeAllFlagged: true), Guid.NewGuid().ToString("D"));
        string hashBefore = session.Snapshot().SurfaceHash;
        string acceptedBefore = session.Snapshot().AcceptedId;

        var secOut = StudioEditExecutor.ExecuteCommand(session, sectionCmd.Command!);
        Must(secOut.Succeeded && !secOut.MutatedGeometry && secOut.CommandKind == "explain",
            $"Expected /explain section to succeed with 0 geometry mutation, got {secOut.CommandKind}: {secOut.ReceiptLine}");
        Equal(hashBefore, session.Snapshot().SurfaceHash);
        Equal(acceptedBefore, session.Snapshot().AcceptedId);
        Must(secOut.ReceiptLine.Contains("cfdw-surf-118", StringComparison.OrdinalIgnoreCase) &&
             secOut.ReceiptLine.Contains("16.2 mm physical root depth", StringComparison.OrdinalIgnoreCase) &&
             secOut.ReceiptLine.Contains("camber", StringComparison.OrdinalIgnoreCase) &&
             secOut.ReceiptLine.Contains("thickness", StringComparison.OrdinalIgnoreCase),
            $"Section explanation must cite active catalog section profile, decimal physical root depth, thickness, and camber rationale: {secOut.ReceiptLine}");
        AssertCopyClean(secOut.ReceiptLine, "/explain section");

        var planOut = StudioEditExecutor.ExecuteCommand(session, offlinePlanform.Command!);
        Must(planOut.Succeeded && !planOut.MutatedGeometry && planOut.CommandKind == "explain-offline",
            $"Expected /explain planform --offline to emit explain-offline outcome, got {planOut.CommandKind}");
        Must(planOut.ReceiptLine != secOut.ReceiptLine &&
             planOut.ReceiptLine.Contains("aspect ratio", StringComparison.OrdinalIgnoreCase) &&
             planOut.ReceiptLine.Contains("taper", StringComparison.OrdinalIgnoreCase),
            $"Planform explanation must differ from section explanation and discuss aspect ratio & taper: {planOut.ReceiptLine}");
        AssertCopyClean(planOut.ReceiptLine, "/explain planform");

        var stiffCmd = StudioSlashCommandParser.Parse("/explain stiffness");
        var stiffOut = StudioEditExecutor.ExecuteCommand(session, stiffCmd.Command!);
        Must(stiffOut.Succeeded &&
             stiffOut.ReceiptLine.Contains("1D beam", StringComparison.OrdinalIgnoreCase) &&
             stiffOut.ReceiptLine.Contains("structural sign-off", StringComparison.OrdinalIgnoreCase),
            $"Stiffness explanation must include Ruling 329 D1 preliminary 1D beam disclosure: {stiffOut.ReceiptLine}");
        AssertCopyClean(stiffOut.ReceiptLine, "/explain stiffness");

        // HOLD-3: LooksLikeDesignQuestion routes interrogative/explanatory questions (even when mentioning geometry verbs)
        // to /explain while keeping polite imperatives ("can you make the tip rounder?") on the geometry-edit path.
        Must(StudioExplainBuilder.LooksLikeDesignQuestion("why did you round the tip corners?"), "Expected 'why did you round...' to classify as design question");
        Must(StudioExplainBuilder.LooksLikeDesignQuestion("explain how to reduce cavitation"), "Expected 'explain how to reduce...' to classify as design question");
        Must(StudioExplainBuilder.LooksLikeDesignQuestion("how does sweep change pitch trim?"), "Expected 'how does sweep change...' to classify as design question");
        Must(StudioExplainBuilder.LooksLikeDesignQuestion("what section is at the tip?"), "Expected 'what section...' to classify as design question");
        Must(!StudioExplainBuilder.LooksLikeDesignQuestion("can you make the tip rounder?"), "Polite edit imperative must not misroute to /explain");
        Must(!StudioExplainBuilder.LooksLikeDesignQuestion("set span to 900mm"), "Direct edit command must not misroute to /explain");
        Must(!StudioExplainBuilder.LooksLikeDesignQuestion("/explain section"), "Slash commands are handled by slash dispatcher, not LooksLikeDesignQuestion");
    }

    private static void TestCustomFormat()
    {
        // CSHARP-CUSTOM-FORMAT-NONZERO-DECIMAL-DIGIT gate: reject ':0.<1-9>}' custom numeric format bugs in src/**/*.cs.
        string repoDir = PlacementTests.RepoRoot();
        var badFormatSpec = new Regex(@"(?<!""):0\.[1-9]\}", RegexOptions.CultureInvariant);
        var offenders = Directory.EnumerateFiles(Path.Combine(repoDir, "src"), "*.cs", SearchOption.AllDirectories)
            .Where(p => !p.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar, StringComparison.Ordinal) &&
                        !p.Contains(Path.DirectorySeparatorChar + "bin" + Path.DirectorySeparatorChar, StringComparison.Ordinal))
            .Where(p => badFormatSpec.IsMatch(File.ReadAllText(p)))
            .Select(p => Path.GetRelativePath(repoDir, p))
            .ToArray();
        Must(offenders.Length == 0, $"CSHARP-CUSTOM-FORMAT-NONZERO-DECIMAL-DIGIT found ':0.<1-9>}}' in: {string.Join(", ", offenders)}");
    }

    private static void TestCreateWingBriefResetAndGeometryEditSectionParity()
    {
        // 1. Exact user Eppler + moustache dihedral wing-creation brief (starting with 'Create a wing for wing foiling...',
        //    without the word 'new') MUST classify as an explicit new-wing creation brief even when a wing is already open!
        const string operatorCreateWingBrief = """
            Create a wing for wing foiling with the following focus:
            - Freeride (bump and jump) and wave riding (waist high to double overhead waves as goal)
            - 90kg rider (advanced rider)
            - assume default board is 85L and sea water (maui)
            - wind range 12kts to 30kts
            - foiling velocity range 8kts to 25kts
            - optimize for the following
              - pitch stability
              - low stall speed
              - acceleration over top-end velocity
              - maneuverability (roll and carve radius for wave riding and bump linking)
              - keep total span under 950mm
              - keep AR above 8.5 but no more than 11
              - target surface area between 600cm2 and 800 cm2 the smaller the better
            - take inspiration from the following foils:
              - F4 foils Orca and Piranha
              - F-one foils Sk8
              - KT Halo and KT Solus
            - I want you to focus on an optimized foil section first then the outline
              - I am partial to Eppler pressure recovery foil sections - consider a derivative/evolution from that
                - must consider range of motion and aoa etc for a wingfoil
                - must consider pitch stability
                - must optimize for ability to get maximal stiffness (manufacturing constraint.. will imply thickness constraints)
                - i care less about pumpability and more about lift, drag, acceleration, control and overall efficiency
            - I want tapered outline with tip chord less than 50% of max chord
                - consider sheered elliptical as a starting point for geometry but then evolve from there
                - leading edge should have more rake than the trailing edge
                - trailing edge should be straighter than the leading edge
            - I want a "w" or "moustache" in terms of dihedral start by thinking of an anhedral shape with the tip "flipped" up at the optimal distance from tip chord to help minimize ventilation - particularly on large tip breaches
            """;

        Must(StudioBriefExtractor.RequestsExplicitNewWingReset(operatorCreateWingBrief),
            "Expected 'Create a wing for wing foiling...' brief to set RequestsExplicitNewWingReset == true so open-wing sessions route to InitialDecomp + InitialCandidate rather than CadEdit.");
        Must(StudioBriefExtractor.RequestsExplicitNewWingReset("Design a hydrofoil for 85 kg wave riding"),
            "Expected 'Design a hydrofoil...' to set RequestsExplicitNewWingReset == true.");
        Must(StudioBriefExtractor.RequestsExplicitNewWingReset("Build me a surf foil under 900 mm span"),
            "Expected 'Build me a surf foil...' to set RequestsExplicitNewWingReset == true.");
        Must(!StudioBriefExtractor.RequestsExplicitNewWingReset("make the foil tip chord smaller and rounder"),
            "Open-wing edit 'make the foil tip chord smaller...' must NOT set RequestsExplicitNewWingReset.");
        Must(!StudioBriefExtractor.RequestsExplicitNewWingReset("design the tip corners rounder"),
            "Open-wing edit 'design the tip corners rounder' must NOT set RequestsExplicitNewWingReset.");
        Must(!StudioBriefExtractor.RequestsExplicitNewWingReset("create a station on the wing"),
            "HOLD-1: 'create a station on the wing' must NOT set RequestsExplicitNewWingReset.");
        Must(!StudioBriefExtractor.RequestsExplicitNewWingReset("create a station at 40% span"),
            "HOLD-1: 'create a station at 40% span' must NOT set RequestsExplicitNewWingReset.");
        Must(!StudioBriefExtractor.RequestsExplicitNewWingReset("create a rounder foil tip"),
            "HOLD-1: 'create a rounder foil tip' must NOT set RequestsExplicitNewWingReset.");
        Must(!StudioBriefExtractor.RequestsExplicitNewWingReset("design a thinner wing section"),
            "HOLD-1: 'design a thinner wing section' must NOT set RequestsExplicitNewWingReset.");
        Must(!StudioBriefExtractor.RequestsExplicitNewWingReset("use a new foil section at the tip"),
            "HOLD-1: 'use a new foil section at the tip' must NOT set RequestsExplicitNewWingReset.");
        Must(!StudioBriefExtractor.RequestsExplicitNewWingReset("do not create a new wing, make the tip rounder"),
            "HOLD-1: negated 'do not create a new wing...' must NOT set RequestsExplicitNewWingReset.");

        var extracted = StudioBriefExtractor.ExtractFromPlainText(operatorCreateWingBrief);
        Must(extracted.MatchedAnyField && extracted.RequestsImmediateSeed,
            "Expected operatorCreateWingBrief to extract deterministic fields and set RequestsImmediateSeed == true.");
        Equal("salt", extracted.Document.Water.Kind);
        Equal("@stated", extracted.Document.Water.KindTag.Kind);
        var areaConstraint = extracted.Document.FindConstraint("target_area");
        Must(areaConstraint?.Quantity is { } aq && Math.Abs(aq.Value - 700.0) < 1e-6,
            $"Expected 'between 600cm2 and 800 cm2' to extract midpoint 700 cm2, got '{areaConstraint?.Quantity?.Format()}'.");

        // HOLD-3: 'AR 9.5 and 800 cm2' (bare 'and' without 'between') must extract target_ar ~ 9.5 and target_area ~ 800 cm2 (never 404.8 cm2!),
        // while 'between 600 and 800 cm2' extracts midpoint 700 cm2.
        var arAndArea = StudioBriefExtractor.ExtractFromPlainText("wingfoil freeride for 85 kg rider, AR 9.5 and 800 cm2");
        var ar95 = arAndArea.Document.FindConstraint("target_ar");
        var area800 = arAndArea.Document.FindConstraint("target_area");
        Must(ar95?.Quantity is { } ar95q && Math.Abs(ar95q.Value - 9.5) < 1e-6,
            $"HOLD-3: Expected target_ar ~ 9.5, got '{ar95?.Quantity?.Format()}'.");
        Must(area800?.Quantity is { } a800q && Math.Abs(a800q.Value - 800.0) < 1e-6,
            $"HOLD-3: Expected target_area ~ 800 cm2 (not averaged with AR 9.5), got '{area800?.Quantity?.Format()}'.");
        var betweenNoFirstUnit = StudioBriefExtractor.ExtractFromPlainText("target area between 600 and 800 cm2");
        var area700 = betweenNoFirstUnit.Document.FindConstraint("target_area");
        Must(area700?.Quantity is { } a700q && Math.Abs(a700q.Value - 700.0) < 1e-6,
            $"HOLD-3: Expected 'between 600 and 800 cm2' -> 700 cm2, got '{area700?.Quantity?.Format()}'.");

        // 2. GeometryEdit contract JSON Schema & prompt rules MUST NOT advertise unsupported AssignProfile or LockChange variants
        //    (preventing LLM-CONTRACT-ENFORCED-NOT-SENT refusal 'Assigning a section from the assistant isn't available yet'),
        //    and MUST instruct models to use TuneSectionProfile instead.
        var geomContract = AssistantResponseContracts.For(AssistantProposalKind.GeometryEdit);
        string geomSchemaJson = geomContract.RenderJsonSchema() ?? "";
        string geomPromptText = geomContract.RenderPromptText();
        Must(!geomSchemaJson.Contains("\"AssignProfile\"", StringComparison.Ordinal),
            "GeometryEdit JSON Schema must not advertise unsupported AssignProfile op variant.");
        Must(!geomSchemaJson.Contains("\"LockChange\"", StringComparison.Ordinal),
            "GeometryEdit JSON Schema must not advertise unsupported LockChange op variant.");
        Must(geomSchemaJson.Contains("\"TuneSectionProfile\"", StringComparison.Ordinal),
            "GeometryEdit JSON Schema must include supported TuneSectionProfile op variant.");
        Must(geomPromptText.Contains("TuneSectionProfile", StringComparison.Ordinal) &&
             geomPromptText.Contains("AssignProfile", StringComparison.Ordinal),
            "GeometryEdit contract rules must explicitly direct section edits to TuneSectionProfile and note AssignProfile is refused.");

        // 3. Defense-in-depth in GuidedAssistantCompiler.Preview: if a non-schema-constrained model still emits AssignProfile
        //    with an admitted catalog section at a station eta (even on a shared single-profile seeded wing!), GuidedAssistantCompiler
        //    normalizes and separates it cleanly instead of failing with 'Assigning a section from the assistant isn't available yet'!
        using var session = new AuthoringSession();
        StudioEditExecutor.ExecuteCommand(
            session,
            StudioSlashCommandParser.Parse("/seed wingfoil-freeride --max-span 930mm --area 740cm2 --rider-kg 90 --acknowledge-flagged").Command!);
        var snap = session.Snapshot();

        var assignTipDraft = new GeometryEditDraftSpec(
            "prop-assign-norm",
            snap.AcceptedId,
            [new GeometryEditOp(GeometryEditOpKind.AssignProfile, null, 1.0, null, null, "cfdw-surf-105", null, null, null)],
            [],
            false,
            true,
            null);
        var assignPreview = GuidedAssistantCompiler.Preview(snap.Source, snap.AcceptedId, assignTipDraft);
        Must(assignPreview.Succeeded && assignPreview.CandidateSourceBytes is not null,
            $"GuidedAssistantCompiler.Preview must normalize AssignProfile('cfdw-surf-105', eta=1.0) on a shared seeded wing, got {assignPreview.ErrorCode}: {assignPreview.ErrorMessage}");
        var afterTipAssign = FoilSource.Parse(assignPreview.CandidateSourceBytes!).Definition!;
        Must(afterTipAssign.Profiles.Length == 2 && afterTipAssign.Assignments[0].Profile != afterTipAssign.Assignments[1].Profile,
            "Separating and replacing tip station on a shared 2-station wing must leave 2 independent profile blocks.");

        // 4. Movable channel point etas in validation-context enable exact ChannelDelta 'w' / 'moustache' dihedral sculpting without AI-NO-POINT-AT-ETA!
        var movableMap = AssistantEditPlanner.MovableChannelEtas(snap.Source);
        var valInput = new AssistantValidationInput(
            AssistantArea.Cad,
            AssistantProposalKind.GeometryEdit,
            CurrentAcceptedId: snap.AcceptedId,
            ExistingStationEtas: [0.0, 1.0],
            MovableChannelEtas: movableMap);
        string renderedCtx = AssistantResponseContracts.RenderValidationContext(valInput) ?? "";
        Must(renderedCtx.Contains("Movable elevation point etas (ChannelDelta):", StringComparison.Ordinal),
            $"Validation context must expose movable elevation point etas for ChannelDelta dihedral sculpting, got:\n{renderedCtx}");

        // 5. HOLD-2: Combining TuneSectionProfile + ChannelDelta('elevation') with out-of-order planform/tip ops
        //    [SetTipCornerRadius(22 mm), SetChordDimension('tip-chord', 25 mm), AdjustRailSweep('leading', 4 deg)]
        //    MUST canonicalize the planform/tip ops into 4-stage order (Sweep -> Chord -> Corner) rather than bailing out
        //    on DSL-TIP-CORNER-BOUNDS when tip chord shrinks from default to 25 mm!
        double midElevEta = movableMap["elevation"][movableMap["elevation"].Count / 2];
        var mixedOutOfOrderDraft = new GeometryEditDraftSpec(
            "prop-mixed-4stage",
            snap.AcceptedId,
            [
                new GeometryEditOp(GeometryEditOpKind.TuneSectionProfile, null, null, null, null, "cfdw-dw-105", null, null, null, EtaStart: 0.0, EtaEnd: 1.0, HoldSpanAndAr: true),
                new GeometryEditOp(GeometryEditOpKind.SetTipCornerRadius, null, null, null, "mm", null, null, null, null, Rail: "leading", RadiusMm: 16.0),
                new GeometryEditOp(GeometryEditOpKind.SetChordDimension, null, null, null, "m", null, null, null, null, TargetValue: 0.025, ChordKind: "tip-chord"),
                new GeometryEditOp(GeometryEditOpKind.AdjustRailSweep, null, null, null, "deg", null, null, null, null, Rail: "leading", SweepDeltaDeg: 4.0),
                new GeometryEditOp(GeometryEditOpKind.ChannelDelta, "elevation", midElevEta, -10.0, "mm", null, null, null, null)
            ],
            [],
            false,
            true,
            null);
        var mixedPreview = GuidedAssistantCompiler.Preview(snap.Source, snap.AcceptedId, mixedOutOfOrderDraft);
        Must(mixedPreview.Succeeded && mixedPreview.CandidateSourceBytes is not null,
            $"HOLD-2: Mixed TuneSectionProfile + ChannelDelta + out-of-order planform/tip ops failed preview: {mixedPreview.ErrorCode} {mixedPreview.ErrorMessage}");
        Equal(GeometryEditOpKind.TuneSectionProfile, mixedPreview.Operations[0].Kind);
        Equal(GeometryEditOpKind.AdjustRailSweep, mixedPreview.Operations[1].Kind);
        Equal(GeometryEditOpKind.SetChordDimension, mixedPreview.Operations[2].Kind);
        Equal(GeometryEditOpKind.SetTipCornerRadius, mixedPreview.Operations[3].Kind);
        Equal(GeometryEditOpKind.ChannelDelta, mixedPreview.Operations[4].Kind);
    }

    private static void TestBriefWordsBound()
    {
        StudioTurnRecord[] turns = [];
        void Add(string kind, string body) => turns = StudioRecords.AddTurn(turns, StudioRecords.CreateTurn(kind, body));
        Add(StudioRecords.BriefWordsKind, "old words");
        Add(StudioRecords.BriefWordsKind, "words that stand");
        for (int i = 0; i < StudioRecords.MaxTurns + 5; i++) Add("slash-command", "/wing help " + i);
        Must(turns.Length == StudioRecords.MaxTurns && StudioRecords.JoinChunks(turns[0].BodyLines) == "words that stand" &&
             turns.Count(t => t.Kind == StudioRecords.BriefWordsKind) == 1 && StudioRecords.JoinChunks(turns[^1].BodyLines).EndsWith("254"),
             "The last words of the brief outlive older turns, inside the bound");
    }

    private static void TestWingCouncil()
    {
        static void Expect(StudioSlashCommand.Wing expected)
        {
            var parsed = StudioSlashCommandParser.Parse(expected.RawCommand);
            Must(parsed.IsValid && parsed.Command == expected, $"Unexpected parse for {expected.RawCommand}: {parsed.ErrorMessage}");
        }

        Expect(new("/wing council", "council"));
        Expect(new("/wing council stop", "council-stop"));
        Expect(new("/wing COUNCIL STOP", "council-stop"));
        Expect(new("/wing council --seed -42", "council", RngSeed: -42));
        Expect(new("/wing council --structured-only --seed 7", "council", RngSeed: 7, StructuredOnly: true));
        Expect(new("/wing strategize --structured-only", "strategize", StructuredOnly: true));
        foreach (int candidates in new[] { 2, 3, 4 })
        foreach (int stations in new[] { 3, 4 })
        {
            string raw = $"/wing council --stations {stations} --candidates {candidates} --seed 77";
            Expect(new(raw, "council", Candidates: candidates, Stations: stations, RngSeed: 77));
        }
    }

    private static void TestSlashWingParsingAndRefusals()
    {
        // 1. /wing and /wing help
        var bare = StudioSlashCommandParser.Parse("/wing");
        Must(bare.IsValid && bare.Command is StudioSlashCommand.Wing { Subcommand: "help" },
            $"Expected /wing to parse as help, got {bare.ErrorCode}: {bare.ErrorMessage}");
        var help = StudioSlashCommandParser.Parse("/wing help");
        Must(help.IsValid && help.Command is StudioSlashCommand.Wing { Subcommand: "help" },
            $"Expected /wing help to parse as help, got {help.ErrorCode}: {help.ErrorMessage}");

        // 2. /wing brief (empty default, structured flags, and natural-language prompt text)
        var briefDefault = StudioSlashCommandParser.Parse("/wing brief");
        Must(briefDefault.IsValid && briefDefault.Command is StudioSlashCommand.Wing { Subcommand: "brief", Brief: { Discipline: null, NaturalBriefText: null } },
            $"Expected bare /wing brief to parse cleanly, got {briefDefault.ErrorCode}: {briefDefault.ErrorMessage}");

        var briefFlags = StudioSlashCommandParser.Parse(
            "/wing brief --discipline downwind --mass-kg 85 --kit-kg 12 --speeds-kn 9.5,14,19.5 --depth-m 0.45 --max-span-m 1.10 --area-cm2 1060 --fuselage-mm 640 --te-floor-mm 0.50 --taper 0.35");
        Must(briefFlags.IsValid && briefFlags.Command is StudioSlashCommand.Wing { Subcommand: "brief", Brief: { } bf },
            $"Expected structured /wing brief to parse, got {briefFlags.ErrorCode}: {briefFlags.ErrorMessage}");
        var bfCmd = ((StudioSlashCommand.Wing)briefFlags.Command!).Brief!;
        Equal("downwind", bfCmd.Discipline);
        Equal(85.0, bfCmd.MassKg);
        Equal(12.0, bfCmd.KitKg);
        Equal(3, bfCmd.SpeedsKn!.Count);
        Equal(9.5, bfCmd.SpeedsKn[0]);
        Equal(19.5, bfCmd.SpeedsKn[2]);
        Equal(0.45, bfCmd.DepthM);
        Equal(1.10, bfCmd.MaxSpanM);
        Must(Math.Abs((bfCmd.TargetAreaM2 ?? 0.0) - 0.106) < 1e-9, $"Expected area 0.106 m2, got {bfCmd.TargetAreaM2}");
        Equal(640.0, bfCmd.FuselageMm);
        Equal(0.50, bfCmd.TeFloorMm);
        Equal(0.35, bfCmd.Taper);

        var briefNatural = StudioSlashCommandParser.Parse("/wing brief 85kg downwind glide wing under 1050mm");
        Must(briefNatural.IsValid && briefNatural.Command is StudioSlashCommand.Wing { Subcommand: "brief", Brief: { } bn } &&
             bn.NaturalBriefText == "85kg downwind glide wing under 1050mm",
            $"Expected plain natural-language /wing brief to retain text, got {briefNatural.ErrorCode}: {briefNatural.ErrorMessage}");

        // 3. /wing strategize
        var stratDefault = StudioSlashCommandParser.Parse("/wing strategize");
        Must(stratDefault.IsValid && stratDefault.Command is StudioSlashCommand.Wing { Subcommand: "strategize" },
            "Expected /wing strategize to parse.");
        var stratOpts = StudioSlashCommandParser.Parse("/wing strategize --candidates 4 --stations 4 --seed 77");
        Must(stratOpts.IsValid && stratOpts.Command is StudioSlashCommand.Wing so &&
             so.Candidates == 4 && so.Stations == 4 && so.RngSeed == 77,
            "Expected /wing strategize options to parse.");

        // 4. /wing goal-seek (--budget and --max-evals)
        var gsBudget = StudioSlashCommandParser.Parse("/wing goal-seek --budget 6 --seed 42");
        Must(gsBudget.IsValid && gsBudget.Command is StudioSlashCommand.Wing gsb &&
             gsb.Subcommand == "goal-seek" && gsb.MaxEvals == 6 && gsb.RngSeed == 42,
            "Expected /wing goal-seek --budget 6 to map to MaxEvals=6.");
        var gsMaxEvals = StudioSlashCommandParser.Parse("/wing goal-seek --max-evals 12 --wall-budget-s 90 --unfreeze-thickness --max-deflection-pct 2.0 --laminate ud-sm-carbon-135");
        Must(gsMaxEvals.IsValid && gsMaxEvals.Command is StudioSlashCommand.Wing gsm &&
             gsm.MaxEvals == 12 && gsm.WallBudgetSeconds == 90 && gsm.UnfreezeThickness &&
             gsm.MaxDeflectionPercentSpan == 2.0 && gsm.LaminateId == "ud-sm-carbon-135",
            "Expected /wing goal-seek --max-evals and stiffness options to parse.");

        // 5. /wing promote <slug>
        var promote = StudioSlashCommandParser.Parse("/wing promote Elliptical-Gull-Glide");
        Must(promote.IsValid && promote.Command is StudioSlashCommand.Wing pr &&
             pr.Subcommand == "promote" && pr.PromoteSlug == "elliptical-gull-glide",
            "Expected /wing promote slug to normalize lowercase.");

        // 6. Structured usage & range refusals (all copy-clean)
        string[] badSyntax =
        [
            "/wing unknown-sub",
            "/wing help extra",
            "/wing promote",
            "/wing promote slug-a slug-b",
            "/wing brief --bogus 1",
            "/wing brief --load-n 900 --mass-kg 85",
            "/wing strategize --bogus 1",
            "/wing brief --structured-only",
            "/wing strategize stop",
            "/wing council stop --seed 1",
            "/wing council --seed 1 stop",
            "/wing council --seed",
            "/wing council --budget 1",
            "/wing goal-seek --bogus 1",
            "/wing goal-seek --budget"
        ];
        foreach (string bad in badSyntax)
        {
            var r = StudioSlashCommandParser.Parse(bad);
            Must(!r.IsValid && r.ErrorCode == StudioSlashCommandParser.SyntaxErrorCode,
                $"Expected syntax refusal for '{bad}', got IsValid={r.IsValid} code={r.ErrorCode}");
            AssertCopyClean(r.ErrorMessage ?? "", $"syntax refusal for {bad}");
        }

        string[] badRange =
        [
            "/wing promote ../escape",
            "/wing promote bad_slug!",
            "/wing strategize --candidates 9",
            "/wing strategize --stations 5",
            "/wing council --candidates 1",
            "/wing council --candidates 5",
            "/wing council --stations 2",
            "/wing council --stations 5",
            "/wing council --seed 2147483648",
            "/wing goal-seek --budget 0",
            "/wing goal-seek --max-evals 999",
            "/wing brief --speeds-kn 20,10"
        ];
        foreach (string bad in badRange)
        {
            var r = StudioSlashCommandParser.Parse(bad);
            Must(!r.IsValid && r.ErrorCode == StudioSlashCommandParser.RangeErrorCode,
                $"Expected range refusal for '{bad}', got IsValid={r.IsValid} code={r.ErrorCode}");
            AssertCopyClean(r.ErrorMessage ?? "", $"range refusal for {bad}");
        }
    }

    private static void TestGrillTreeStiffnessTension()
    {
        var thinDoc = FoilReq2Parser.Parse(ThinWovenFoilReq2).Document!;
        // Add drop_speed so Q3 is satisfied and stiffness_tension is the immediate active question.
        var readyForStiffness = thinDoc with
        {
            Objectives = [.. thinDoc.Objectives, new CfdWorkbench.Core.Notebook.FoilReqObjective("drop_speed", ">=", new CfdWorkbench.Core.Notebook.FoilReqQty(24.0, "kn"), null, false, new CfdWorkbench.Core.Notebook.FoilReqPriority("high"), new CfdWorkbench.Core.Notebook.FoilReqTag("@stated"))]
        };

        var state = CfdWorkbench.Core.Notebook.GrillTreeEngine.EvaluateState(
            readyForStiffness, FoilReq2Validator.Validate(readyForStiffness), []);
        Must(state.ActiveQuestion is { QuestionId: CfdWorkbench.Core.Notebook.GrillTreeEngine.StiffnessTensionId },
            $"Expected stiffness_tension active question, got '{state.ActiveQuestion?.QuestionId ?? "<null>"}'");
        var q = state.ActiveQuestion!;
        Equal(3, q.Options.Count);
        AssertCopyClean(q.Category + " " + q.Prompt + " " + string.Join(" ", q.Options.Select(o => o.Label)), "stiffness grill question");

        // Option 1: upgrade layup & root t/c clears STU-STIFFNESS-TENSION.
        var upgraded = CfdWorkbench.Core.Notebook.GrillTreeEngine.ResolveQuestion(
            readyForStiffness,
            CfdWorkbench.Core.Notebook.GrillTreeEngine.StiffnessTensionId,
            CfdWorkbench.Core.Notebook.GrillTreeEngine.StiffnessUpgradeLayupOptionId);
        Must(!FoilReq2Validator.Validate(upgraded).Findings.Any(f => f.Code == FoilReq2Validator.StiffnessTensionCode),
            "Upgrade option must resolve STU-STIFFNESS-TENSION");
        Must(FoilReq2Parser.Parse(FoilReq2Serializer.Format(upgraded)).IsValid, "Upgraded brief must round-trip");

        // Option 2: relax deflection target clears STU-STIFFNESS-TENSION.
        var relaxed = CfdWorkbench.Core.Notebook.GrillTreeEngine.ResolveQuestion(
            readyForStiffness,
            CfdWorkbench.Core.Notebook.GrillTreeEngine.StiffnessTensionId,
            CfdWorkbench.Core.Notebook.GrillTreeEngine.StiffnessRelaxTargetOptionId);
        Must(!FoilReq2Validator.Validate(relaxed).Findings.Any(f => f.Code == FoilReq2Validator.StiffnessTensionCode),
            "Relax option must resolve STU-STIFFNESS-TENSION");
        Must(FoilReq2Parser.Parse(FoilReq2Serializer.Format(relaxed)).IsValid, "Relaxed brief must round-trip");

        // Option 3: keep current layup and flag tension records @skipped on stiffness_tension.
        var flagged = CfdWorkbench.Core.Notebook.GrillTreeEngine.ResolveQuestion(
            readyForStiffness,
            CfdWorkbench.Core.Notebook.GrillTreeEngine.StiffnessTensionId,
            CfdWorkbench.Core.Notebook.GrillTreeEngine.StiffnessKeepFlaggedOptionId);
        Must(FoilReq2Validator.Validate(flagged).Findings.Any(f => f.Code == FoilReq2Validator.StiffnessTensionCode),
            "Flag option must keep original stiffness tension visible in validator");
        Must(flagged.OpenQuestions.Any(oq => oq.Id == CfdWorkbench.Core.Notebook.GrillTreeEngine.StiffnessTensionId && oq.State == "@skipped"),
            "Flag option must record stiffness_tension @skipped");
        Must(CfdWorkbench.Core.Notebook.GrillTreeEngine.NextQuestion(flagged, []) is null,
            "Once flagged, stiffness_tension is no longer active until reopened");

        // Reopen flips @skipped back to @open and re-offers stiffness_tension.
        var reopened = CfdWorkbench.Core.Notebook.GrillTreeEngine.ReopenQuestion(
            flagged, CfdWorkbench.Core.Notebook.GrillTreeEngine.StiffnessTensionId);
        Must(reopened.OpenQuestions.Any(oq => oq.Id == CfdWorkbench.Core.Notebook.GrillTreeEngine.StiffnessTensionId && oq.State == "@open"),
            "Reopen must set stiffness_tension back to @open");
        Equal(CfdWorkbench.Core.Notebook.GrillTreeEngine.StiffnessTensionId,
            CfdWorkbench.Core.Notebook.GrillTreeEngine.NextQuestion(reopened, [])?.QuestionId);

        // Coordinate firewall holds on custom answers to stiffness_tension.
        Refuses(CfdWorkbench.Core.Notebook.FoilReqValidator.CoordForbiddenCode, () =>
            CfdWorkbench.Core.Notebook.GrillTreeEngine.ResolveQuestion(
                readyForStiffness,
                CfdWorkbench.Core.Notebook.GrillTreeEngine.StiffnessTensionId,
                null,
                "0.0 0.0, 0.25 0.04, 0.5 0.06, 0.75 0.03, 1.0 0.0"));
    }

    private static void AssertCopyClean(string text, string label)
    {
        var lab = Lab01CopyLint.CheckText(text);
        Must(lab.Passed, $"{label} failed Lab01CopyLint: {string.Join(", ", lab.Violations.Select(v => v.Snippet))}");
        var bannedMatch = Lab01BannedRegex.Match(text);
        Must(!bannedMatch.Success, $"{label} matched LAB-01 banned superlative '{bannedMatch.Value}' in: {text}");
        string cleaned = text.Replace("UTF-8", "", StringComparison.Ordinal).Replace("SHA-256", "", StringComparison.Ordinal);
        var idMatch = Fr020InternalIdRegex.Match(cleaned);
        Must(!idMatch.Success, $"{label} matched FR-020 internal ID '{idMatch.Value}' in: {text}");
        Must(!text.Contains("Grill-Me", StringComparison.OrdinalIgnoreCase) &&
             !text.Contains("Accepted source bytes", StringComparison.OrdinalIgnoreCase),
            $"{label} contains FR-020 forbidden jargon in: {text}");
    }

    private static void Must(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
