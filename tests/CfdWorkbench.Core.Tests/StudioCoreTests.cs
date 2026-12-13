using System.Text;
using System.Text.RegularExpressions;
using CfdWorkbench.Core;
using CfdWorkbench.Core.Assistant;
using CfdWorkbench.Core.CfdRun;
using CfdWorkbench.Core.Studio;
using static CfdWorkbench.Core.Tests.IdentityTests;

namespace CfdWorkbench.Core.Tests;

/// <summary>
/// Wave 1 (`w1a-studio-core`) pure zero-I/O verification suite for <c>CfdWorkbench.Core.Studio</c>:
/// <list type="bullet">
///   <item><c>FoilReq 2.0</c> EBNF parse/round-trip, mandatory <c>StiffnessBlock</c> sizing-only scope (ADR-0017), and cavitation/stiffness tension detection.</item>
///   <item><c>SimReq 1.0</c> EBNF parse/round-trip, <c>SimReqCompiler</c> → <c>TypedCaseModel[]</c>, and <c>OpenFoamCaseEmitter</c> <c>InSituSurfaceWriteInterval</c> inside <c>TYPES_ALLOWED</c>.</item>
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
        Check("Studio_FoilReq2_ParseFormatRoundTripAndHash", TestFoilReq2RoundTrip);
        Check("Studio_FoilReq2_StiffnessScopeAndTensionDetection", TestFoilReq2StiffnessValidation);
        Check("Studio_SimReq1_ParseCompileAndInSituEmitterLint", TestSimReqCompileAndEmitter);
        Check("Studio_SlashCommands_ExecuteRefusalRepairAndUndo", TestSlashCommandsAndExecutor);
        Check("Studio_SlashBatch_SplitContinueCommentsAndPlainBrief", TestSlashBatchSplitAndParse);
        Check("Studio_TerminalHistory_LineAwareNavigationDraftAndEscStash", TestTerminalHistory);
        Check("Studio_ProofLedger_StalenessDerivedFromSurfaceHash", TestProofLedgerStaleness);
        Check("Studio_Narrative_ThreePartAndLab01Fr020Clean", TestNarrativeAndCopyClean);
        Check("Studio_Envelope_FormatChunkingReopenAndTamperRefusal", TestEnvelopeStudioRoundTrip);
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

    private static void TestSimReqCompileAndEmitter()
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
                regime: steady_rans_kOmegaSST;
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
                in_situ_interval: 200;
                est_wall_minutes: 18;
              }
            }
            """;

        var parsed = SimReqParser.Parse(simReqText);
        Must(parsed.IsValid && parsed.Document is not null, parsed.ErrorMessage ?? "SimReq 1.0 parse failed");
        var doc = parsed.Document!;
        Equal(2, doc.Scenarios.Count);
        Equal(200, doc.Execution.InSituInterval);

        string formatted = SimReqSerializer.Format(doc);
        var reparsed = SimReqParser.Parse(formatted);
        Must(reparsed.IsValid && reparsed.Document is not null, reparsed.ErrorMessage ?? "SimReq round-trip parse failed");
        Equal(SimReqSerializer.ComputeContentHash(doc), SimReqSerializer.ComputeContentHash(reparsed.Document!));

        // Stale surface hash refused.
        var staleCheck = SimReqValidator.Validate(doc, new string('f', 64));
        Must(staleCheck.HasBlockingError && staleCheck.Findings.Any(f => f.Code == SimReqValidator.StaleSurfaceCode),
            "Mismatched surface_hash must trigger STU-SIMREQ-STALE");

        // Compile into TypedCaseModel[] + verify M4 lint & InSituSurfaceWriteInterval in controlDict.
        var compiled = SimReqCompiler.Compile(doc, snap.Source, snap.AcceptedId);
        Must(compiled.Succeeded && compiled.Cases.Count == 2, compiled.ErrorMessage ?? "SimReq compile failed");
        var firstCase = compiled.Cases[0];
        Equal(200, firstCase.InSituSurfaceWriteInterval);
        Equal(TurbulenceModelKind.KOmegaSst, firstCase.TurbulenceModel);
        Equal(MeshGenerator.Structured, firstCase.EffectiveMesh.Mesher);

        var files = OpenFoamCaseEmitter.EmitCaseFiles(firstCase);
        OpenFoamCaseEmitter.ValidateNoUnsafeTokens(files);
        string controlDict = files["system/controlDict"];
        int wingSurfaceIdx = controlDict.IndexOf("wingSurface", StringComparison.Ordinal);
        int wingYPlusIdx = controlDict.IndexOf("wingYPlus", StringComparison.Ordinal);
        Must(wingSurfaceIdx > 0 && wingYPlusIdx > wingSurfaceIdx, "wingSurface block missing");
        string wingSurfaceBlock = controlDict[wingSurfaceIdx..wingYPlusIdx];
        Must(wingSurfaceBlock.Contains("writeControl    timeStep;", StringComparison.Ordinal) &&
             wingSurfaceBlock.Contains("writeInterval   200;", StringComparison.Ordinal),
            "wingSurface must emit writeControl timeStep; writeInterval 200; when InSituSurfaceWriteInterval is set");

        // Null InSituSurfaceWriteInterval preserves legacy writeTime behavior.
        var legacyCase = firstCase with { InSituSurfaceWriteInterval = null };
        var legacyFiles = OpenFoamCaseEmitter.EmitCaseFiles(legacyCase);
        OpenFoamCaseEmitter.ValidateNoUnsafeTokens(legacyFiles);
        string legacyControl = legacyFiles["system/controlDict"];
        int lwIdx = legacyControl.IndexOf("wingSurface", StringComparison.Ordinal);
        int lyIdx = legacyControl.IndexOf("wingYPlus", StringComparison.Ordinal);
        Must(legacyControl[lwIdx..lyIdx].Contains("writeControl    writeTime;", StringComparison.Ordinal),
            "Legacy null InSituSurfaceWriteInterval must preserve writeControl writeTime;");
        Must(firstCase.ComputeCaseModelHash() != legacyCase.ComputeCaseModelHash(),
            "InSituSurfaceWriteInterval must distinguish case model hash when set");

        // 4 scenario points refused by grammar.
        int scenEnd = simReqText.IndexOf("  physics {", StringComparison.Ordinal);
        int closeBrace = simReqText.LastIndexOf('}', scenEnd);
        string badFour = simReqText[..closeBrace] +
            "    point p3 { intent: \"p3\"; speed: 12 kn @stated; trim: fixed_alpha(3 deg) @stated; depth_ref: 0.4 m @stated; }\n" +
            "    point p4 { intent: \"p4\"; speed: 18 kn @stated; trim: fixed_alpha(2 deg) @stated; depth_ref: 0.4 m @stated; }\n" +
            simReqText[closeBrace..];
        Must(!SimReqParser.Parse(badFour).IsValid, "SimReq with 4 scenario points must be refused");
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
            /edit span 920mm \
              --rail trailing
            """;
        var scriptLines = StudioSlashCommandParser.SplitBatchCommands(script);
        Equal(3, scriptLines.Count);
        Equal("/edit washout -0.6deg", scriptLines[0]);
        Equal("/edit tc 11.4%", scriptLines[1]);
        Equal("/edit span 920mm --rail trailing", scriptLines[2]);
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
              physics { regime: steady_rans_kOmegaSST; water: ittc_seawater(15 C); cavitation_mode: single_phase_cp_screen; }
              verification { mesher: structured @defaulted; density: standard @defaulted; yplus_p95_max: 1.0; cl_half_band: 0.001; cd_half_band: 0.0002; max_iterations: 2000; }
              execution { pressure_arm: cpu_gamg @defaulted; in_situ_interval: 200; est_wall_minutes: 12; }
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
