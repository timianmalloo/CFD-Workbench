using System.Text.Json;
using System.Text.RegularExpressions;
using CfdWorkbench.Core.Assistant;
using CfdWorkbench.Core.Explain;
using CfdWorkbench.Core.Notebook;
using CfdWorkbench.Core.Studio;
using static CfdWorkbench.Core.Tests.IdentityTests;

namespace CfdWorkbench.Core.Tests;

internal static class ExplainAndScorecardTests
{
    private static readonly Regex InternalRuleIdRegex = new(
        @"\b[A-Z]{2,}-\d[A-Za-z0-9-]*",
        RegexOptions.CultureInvariant);

    private static readonly JsonSerializerOptions CamelCase = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    public static void Run()
    {
        Check("ExplainCatalog_HasAtLeast58TopicsAcrossSevenCategories_AndAliasesResolve", () =>
        {
            var all = EngineeringExplainCatalog.All;
            if (all.Count < 58)
                throw new InvalidOperationException($"Expected >= 58 explain topics, got {all.Count}");

            string[] requiredCategories =
            [
                "Workflow",
                "Planform & CAD",
                "2D Section",
                "Riding Physics",
                "Hydrodynamics & Polars",
                "Structural Sizing",
                "3D CFD & Results"
            ];
            foreach (string cat in requiredCategories)
            {
                int count = EngineeringExplainCatalog.ByCategory(cat).Count;
                if (count < 4)
                    throw new InvalidOperationException($"Category '{cat}' has only {count} topics");
            }

            string[] requiredAliases = ["span", "ar", "moustache", "cp", "ld", "sigma", "vcrit", "yplus", "scorecard", "infeasible"];
            foreach (string alias in requiredAliases)
            {
                if (EngineeringExplainCatalog.TryGet(alias) is null)
                    throw new InvalidOperationException($"Alias '{alias}' did not resolve in EngineeringExplainCatalog");
            }
        });

        Check("ExplainCatalog_EveryTopicPassesLab01AndCopyIdHygiene", () =>
        {
            foreach (var t in EngineeringExplainCatalog.All)
            {
                string[] fields = [t.Title, t.Category, t.What, t.Why, t.How, t.UnitOrFormula];
                foreach (string field in fields)
                {
                    if (string.IsNullOrWhiteSpace(field))
                        throw new InvalidOperationException($"Topic '{t.TopicId}' has an empty field");

                    var lint = Lab01CopyLint.CheckText(field);
                    if (!lint.Passed)
                    {
                        string detail = string.Join(", ", lint.Violations.Select(v => $"{v.Rule}:{v.Snippet}"));
                        throw new InvalidOperationException($"Topic '{t.TopicId}' failed LAB copy lint ({detail}) in: {field}");
                    }

                    foreach (Match m in InternalRuleIdRegex.Matches(field))
                    {
                        if (m.Value is "UTF-8" or "SHA-256")
                            continue;
                        throw new InvalidOperationException($"Topic '{t.TopicId}' contains internal ID token '{m.Value}' in: {field}");
                    }
                }
            }
        });

        Check("RevisionGoalScorecard_ThreeWayComparison_ScoresMetTightAndGap_WithCleanCopy", () =>
        {
            string dsl = """
                foilreq "2.0" {
                  brief {
                    discipline: wingfoil-surf;
                    skill: advanced;
                  }
                  rider {
                    mass: 90 kg @stated;
                    foil_mass: 7.5 kg @stated;
                  }
                  water {
                    kind: salt @stated;
                    temp: 22 C @stated;
                    depth_ref: 0.35 m @stated;
                  }
                  envelope {
                    target_area: ~ 700 cm2 soft(0.9) @stated;
                    target_ar: >= 8.5 hard @stated;
                    target_ar: <= 11.0 hard @stated;
                  }
                  stiffness {
                    construction: skin_over_core @defaulted;
                    laminate: ud-sm-carbon-135 @defaulted;
                    max_tip_deflection: <= 3.5 % hard @defaulted;
                    scope: "sizing-only-not-structural-signoff";
                  }
                  objectives {
                    takeoff_speed: <= 8 kn high @stated;
                    cavitation_ceiling: >= 25 kn hard @stated;
                  }
                }
                """;
            var parsed = FoilReq2Parser.Parse(dsl);
            if (!parsed.IsValid || parsed.Document is null)
                throw new InvalidOperationException($"FoilReq2 parse failed: {parsed.ErrorMessage}");

            var targets = RevisionGoalTargets.FromFoilReq2(parsed.Document, "Maui 90 kg wave brief");
            Equal(700.0, targets.TargetAreaCm2);
            Equal(8.5, targets.MinAspectRatio);
            Equal(11.0, targets.MaxAspectRatio);
            Equal(25.0, targets.MinVCritKnots);

            var r1 = new RevisionSnapshotInput(
                RevisionLabel: "r1",
                ProvenanceNote: "Initial council seed",
                SpanMm: 790.0,
                AreaCm2: 745.0,
                AspectRatio: 8.38,
                RootChordMm: 132.0,
                TipChordMm: 58.0,
                RootThicknessPercent: 11.2,
                CruiseGlideLd: 20.4,
                CruiseSpeedKnots: 15.0,
                TakeoffSpeedKnots: 9.8,
                CavitationVCritKnots: 23.9,
                PitchMomentCm: -0.092,
                TipDeflectionPercent: 2.8);

            var r2 = r1 with
            {
                RevisionLabel = "r2",
                ProvenanceNote = "Prompt moustache arch + AR trim",
                SpanMm = 825.0,
                AreaCm2 = 706.0,
                AspectRatio = 9.64,
                TipChordMm = 54.0,
                CruiseGlideLd = 22.1,
                TakeoffSpeedKnots = 9.3,
                CavitationVCritKnots = 25.4,
                PitchMomentCm = -0.084,
                TipDeflectionPercent = 3.1
            };

            var r3 = r2 with
            {
                RevisionLabel = "r3",
                ProvenanceNote = "CAD 2D aft-camber & tip sculpt",
                AreaCm2 = 701.0,
                AspectRatio = 9.71,
                CruiseGlideLd = 22.8,
                TakeoffSpeedKnots = 9.1,
                CavitationVCritKnots = 26.6,
                PitchMomentCm = -0.058,
                TipDeflectionPercent = 3.0
            };

            var report = RevisionGoalScorecard.Compare(targets, [r1, r2, r3]);
            Equal(3, report.RevisionLabels.Count);
            if (report.MetCountsByRevision["r3"] <= report.MetCountsByRevision["r1"])
                throw new InvalidOperationException($"Expected r3 met count ({report.MetCountsByRevision["r3"]}) > r1 ({report.MetCountsByRevision["r1"]})");
            // r3 closes every gap but the takeoff: 9.1 kn is over the stated 8 kn.
            Equal("takeoff_kn", string.Join(",", report.Rows.Where(r => r.Cells[2].Status == GoalSatisfactionKind.Gap).Select(r => r.MetricId)));
            Equal(1, report.GapCountsByRevision["r3"]);

            var lint = Lab01CopyLint.CheckText(report.PlainEnglishSummary);
            if (!lint.Passed)
                throw new InvalidOperationException("Scorecard summary failed LAB copy lint: " + report.PlainEnglishSummary);
            if (!report.PlainEnglishSummary.Contains("r3 is top-ranked", StringComparison.Ordinal))
                throw new InvalidOperationException("Expected r3 to be top-ranked in summary: " + report.PlainEnglishSummary);
        });

        TruthfulRows();
    }

    // TV r2: a status needs a stated target or a computed quantity. Each check reads the words and the status that the surfaces draw.
    private static void TruthfulRows()
    {
        Check("TvR2_CruiseGlide_WithoutAStatedTarget_IsNotMet_AndDoesNotRank", () =>
        {
            var low = Wing("r1") with { AreaCm2 = 700, CruiseGlideLd = 3.0 };
            var report = RevisionGoalScorecard.Compare(Goals("target_area: ~ 700 cm2 soft(0.9) @stated;"), [low, low with { RevisionLabel = "r2", CruiseGlideLd = 30.0 }]);
            Equal("No target stated | 3.0 Informational | 30.0 Informational", Shown(report, "cruise_ld"));

            // The wing with the stated area leads, although only the other one has a run.
            var ran = Wing("r2") with { AreaCm2 = 760, CruiseGlideLd = 3.0 };
            Equal("r1", Top(RevisionGoalScorecard.Compare(Goals("target_area: ~ 700 cm2 soft(0.9) @stated;"), [low with { CruiseGlideLd = null }, ran])));
        });

        Check("TvR2_Takeoff_IsJudgedAgainstTheLimitThatTheRowShows", () =>
        {
            var goals = Goals("target_area: ~ 700 cm2 soft(0.9) @stated;", "takeoff_speed: <= 10 kn high @stated;");
            var at = Wing("r1") with { TakeoffSpeedKnots = 10.0 };
            var report = RevisionGoalScorecard.Compare(goals, [at, at with { RevisionLabel = "r2", TakeoffSpeedKnots = 11.7 }]);
            Equal("<= 10.0 kn | 10.0 kn TightMargin | 11.7 kn Gap", Shown(report, "takeoff_kn"));
            Equal("Lowest speed (load 834 N)", report.Rows.Single(r => r.MetricId == "takeoff_kn").Label);
            Equal(true, report.MandatoryNotices.Contains("The lowest speed is computed: from there the wing carries the load inside every limit of the lift method. Stall is not modelled; the real lowest speed may be higher."), string.Join(" / ", report.MandatoryNotices));
        });

        Check("TvR2_Taper_IsScoredOnlyAgainstTheBrief_AndAnInventedTargetDoesNotRank", () =>
        {
            // r1 misses the stated area by 8.6 %. r2 has the stated area. Only the invented 0.32 .. 0.65 put r1 first.
            var r1 = Wing("r1") with { AreaCm2 = 760, TipChordMm = 52 };
            var r2 = Wing("r2") with { AreaCm2 = 700, TipChordMm = 36.4 };
            var silent = RevisionGoalScorecard.Compare(Goals("target_area: ~ 700 cm2 soft(0.9) @stated;"), [r2, r1]);
            Equal("r2", Top(silent));
            Equal("No target stated | 0.28 Informational | 0.40 Informational", Shown(silent, "taper"));

            var stated = RevisionGoalScorecard.Compare(Goals("target_area: ~ 700 cm2 soft(0.9) @stated;\n    taper: ~ 0.28 soft(0.85) @stated;"), [r2, r1]);
            Equal("~ 0.28 (+/-6%) | 0.28 Met | 0.40 Gap", Shown(stated, "taper"));
            var below = RevisionGoalScorecard.Compare(Goals("taper: <= 0.3 soft(0.85) @stated;"), [r2, r1]);
            Equal("<= 0.30 | 0.28 Met | 0.40 Gap", Shown(below, "taper"));
        });

        Check("TvR2_WithoutAnyStatedTarget_NoRevisionIsRanked", () =>
        {
            var report = RevisionGoalScorecard.Compare(new RevisionGoalTargets("Active Studio brief"), [Wing("r1"), Wing("r2")]);
            Equal(true, report.PlainEnglishSummary.StartsWith("Compared r1 vs r2 against Active Studio brief: No revision is ranked, because no row has a stated target.", StringComparison.Ordinal), report.PlainEnglishSummary);
        });

        // ST r6, Ruling 438 AW-05: a target that Workbench inferred or set is shown, and it judges nothing.
        Check("StR6_Scorecard_AnInferredTargetIsShownAndJudgesNothing", () =>
        {
            var goals = Goals("max_span: <= 900 mm soft(0.85) @inferred(\"from the discipline\");\n    taper: ~ 0.40 soft(0.85) @inferred;", "takeoff_speed: <= 10 kn high @inferred(\"from the wind\"); top_speed: >= 25 kn high @inferred(\"from the wind\");");
            var report = RevisionGoalScorecard.Compare(goals, [Wing("r1") with { TakeoffSpeedKnots = 9.0, CavitationVCritKnots = 20.0 }]);
            Equal("<= 900 mm (inferred) | 840 mm Informational", Shown(report, "span"));
            Equal("~ 0.40 (+/-6%) (inferred) | 0.40 Informational", Shown(report, "taper"));
            Equal("<= 10.0 kn (inferred) | 9.0 kn Informational", Shown(report, "takeoff_kn"));
            Equal(">= 25.0 kn (inferred) | 20.0 kn Informational", Shown(report, "vcrit_kn"));
            Equal("", Top(report));
        });

        Check("StR6_Scorecard_TheEndsOfAStatedSpeedRangeJudge", () =>
        {
            var goals = RevisionGoalTargets.FromFoilReq2(StudioBriefExtractor.ExtractFromPlainText("90 kg rider, 10 to 20 kn").Document);
            var report = RevisionGoalScorecard.Compare(goals, [Wing("r1") with { TakeoffSpeedKnots = 10.4, CavitationVCritKnots = 24.0 }]);
            Equal("<= 10.0 kn | 10.4 kn Gap", Shown(report, "takeoff_kn"));
            Equal(">= 20.0 kn | 24.0 kn Met", Shown(report, "vcrit_kn"));
        });

        Check("StR6_Scorecard_TheAreaIsJudgedAgainstTheStatedRange", () =>
        {
            string Area(string brief, double cm2) => Shown(RevisionGoalScorecard.Compare(
                RevisionGoalTargets.FromFoilReq2(StudioBriefExtractor.ExtractFromPlainText(brief).Document), [Wing("r1") with { AreaCm2 = cm2 }]), "area");
            // 880 is inside the stated range and 10 % from its middle.
            Equal("700 .. 900 cm2 | 880.0 cm2 Met", Area("90 kg rider, area between 700 and 900 cm2", 880));
            Equal("700 .. 900 cm2 | 960.0 cm2 Gap", Area("90 kg rider, area between 700 and 900 cm2", 960));
            // A limit is no middle: a smaller wing keeps it.
            Equal("<= 900 cm2 | 700.0 cm2 Met", Area("90 kg rider, area at most 900 cm2", 700));
        });

        Check("StR6_Scorecard_NobodysPitchLimitJudgesNothing", () =>
        {
            foreach (var goals in new[] { Goals("target_area: ~ 700 cm2 soft(0.9) @stated;"), RevisionGoalTargets.FromGoalState(
                DisciplinePresets.BuildGoalState("st-r6", null, null, DisciplinePresets.ResolvePurpose("surf"), DisciplinePresets.DefaultSoftTargets(DisciplinePresets.ResolvePurpose("surf").Preset))) })
                Equal("No target stated | -0.200 Informational", Shown(RevisionGoalScorecard.Compare(goals, [Wing("r1") with { PitchMomentCm = -0.2 }]), "pitch_cm"));
        });

        Check("TvR2_SparDeflection_WithoutAStatedLimit_IsNotMet", () =>
        {
            var report = RevisionGoalScorecard.Compare(new RevisionGoalTargets("Active Studio brief"), [Wing("r1") with { TipDeflectionPercent = 2.2 }]);
            Equal("No target stated | 2.20 % Informational", Shown(report, "spar_deflection"));
        });

        Check("TvR2_NotebookTakeoff_IsJudgedByTheLiftThatTheLoadNeeds", () =>
        {
            // 110 kg and 15 kg of assumed gear at 10 kn on 700 cm2 need CL 1.290. The stored point, from the fixed lift line, has CL 0.84.
            string rider = "mass: 110 kg @stated;", span = "max_span: <= 840 mm hard @stated;";
            var takeoff = Point("takeoff", 10.0, 7.5, 0.84);
            Equal("CL needed <= 0.95 | CL 1.290, beyond the lift method, which ends at 1.0, needed to carry 1226 N at 10.0 kn (assumed: 15 kg of gear) | Tradeoff",
                Clause(Brief(rider, span, "takeoff_speed: <= 10 kn high @stated;"), "op.takeoff", takeoff));
            Equal("CL needed <= 0.95 | CL 0.573 needed to carry 1226 N at 15.0 kn (assumed: the rider mass, 15 kg of gear, the speed) | Pass",
                Clause(Brief("mass: 110 kg @defaulted;", span), "op.takeoff", takeoff with { SpeedKn = 15.0 }));
            Equal("CL needed <= 0.95 | Not assessed: the brief states no rider mass | Not assessed",
                Clause(Brief("foil_mass: 5 kg @stated;", span), "op.takeoff", takeoff));
            // A point that the method refused does not hide what the load needs.
            Equal("CL needed <= 0.95 | CL 0.573 needed to carry 1226 N at 15.0 kn (assumed: 15 kg of gear, the speed). Not assessed at 15.0 kn: test | Unavailable",
                Clause(Brief(rider, span), "op.takeoff", takeoff with { SpeedKn = 15.0, UnavailableReason = "Not assessed at 15.0 kn: test" }));
            // Another point never stands in for the takeoff.
            Equal(null, Clause(Brief(rider, span), "op.takeoff", takeoff with { OpId = "steep_drop", SpeedKn = 24.0 }));
        });

        Check("TvR2_NotebookPoint_ThatDoesNotCarryTheLoad_IsNoPass", () =>
        {
            var brief = Brief("mass: 85 kg @stated;", "max_span: <= 840 mm hard @stated;");
            // 100 kg on 700 cm2 need CL 0.459 at 15 kn and 0.179 at 24 kn.
            Equal("No target stated | Wing-only L/D 24.6 at 15.0 kn; not trimmed, the lift is 0.87 times the load | Info",
                Clause(brief, "op.glide", Point("glide", 15.0, 2.4, 0.40) with { StoredWingOnlyLd = 24.6 }));
            Equal("No target stated | Wing-only L/D 24.6 at 15.0 kn | Info",
                Clause(brief, "op.glide", Point("glide", 15.0, 2.9, 0.4585) with { StoredWingOnlyLd = 24.6 }));
            var drop = Point("steep_drop", 24.0, 0.8, 0.27) with { DepthUnset = false, CpMin = -0.98, Sigma = 1.332, CavMargin = 1.36, VCritKn = 28.0 };
            Equal("sigma / (-Cp_min) >= 1.15 | sigma 1.332, -Cp_min 0.98, margin 1.36, V_crit 28.0 kn; not trimmed, the lift is 1.51 times the load | Not assessed",
                Clause(brief, "op.cavitation", drop));
            Equal(true, Clause(brief, "op.cavitation", drop with { Cl = 0.179 })!.EndsWith("V_crit 28.0 kn | Pass", StringComparison.Ordinal));
            // A warning stays a warning.
            Equal(true, Clause(brief, "op.cavitation", drop with { CavMargin = 0.9 })!.EndsWith("| Violated", StringComparison.Ordinal));
        });

        Check("TvR2_ModelContext_MarksAPointThatDoesNotCarryTheLoad", () =>
        {
            var brief = Brief("mass: 85 kg @stated;", "max_span: <= 840 mm hard @stated;");
            var drop = Point("steep_drop", 24.0, 0.0, 0.2185) with { DepthUnset = false, CpMin = -0.5, Sigma = 1.02, CavMargin = 2.04, VCritKn = 34.3 };
            string Line(CandidateOperatingPointSummary op)
            {
                var candidate = Candidate(op);
                return RequirementScorecard.FormatSolverContext(RequirementScorecard.Evaluate(brief, candidate.ReqVersionId, candidate), candidate).Split('\n')[1];
            }
            Equal(true, Line(drop).EndsWith(" decides_nothing: not trimmed, the lift is 1.22 times the load", StringComparison.Ordinal), Line(drop));
            Equal(false, Line(drop with { Cl = 0.1791 }).Contains("decides_nothing", StringComparison.Ordinal));
        });

        Check("TvR2_StoredDrag_IsReadThroughItsRuleOnly", () =>
        {
            // The stored names are for the record and for the runner that writes it. Every other reader takes Cd, WingOnlyLd, Ncrit2Ld and Ncrit4Ld.
            string src = Path.Combine(PlacementTests.RepoRoot(), "src");
            var readers = Directory.EnumerateFiles(src, "*.cs", SearchOption.AllDirectories)
                .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                    && Path.GetFileName(f) is not ("NotebookRecords.cs" or "NotebookCandidateRunner.cs")
                    && Regex.IsMatch(File.ReadAllText(f), @"\bStored(Cd|WingOnlyLd|Ncrit2Ld|Ncrit4Ld)\b")).Select(Path.GetFileName).ToArray();
            Equal("", string.Join(", ", readers));
        });

        Check("TvR2_StoredGlide_ThatLeftOutTheInducedDrag_IsReadNowhere", () =>
        {
            const string words = "Not assessed: it left out the induced drag";
            var brief = Brief("mass: 85 kg @stated;", "max_span: <= 840 mm hard @stated;");
            // As the runner wrote it up to this round.
            var stored = JsonSerializer.Deserialize<CandidateOperatingPointSummary>("""{"opId":"glide","speedKn":15,"alphaDeg":3.17,"cl":0.4585,"cd":0.00881,"wingOnlyLd":56.5,"ncrit2Ld":55,"ncrit4Ld":58,"reMac":500000,"cpMin":null,"sigma":null,"cavMargin":null,"vCritKn":null,"governingEta":0,"hOverCRoot":null,"frH":null,"depthUnset":true,"methodVersion":"cfdw.vlm-strip/1.4.0/panel200-gov400-te3\u002BPanelMethod200p","unavailableReason":null,"solverWallMs":1}""", CamelCase)!;
            Equal("No target stated | " + words + " | Unavailable", Clause(brief, "op.glide", stored));

            var old = Candidate(stored) with { CandidateId = "v1" };
            var now = Candidate(Point("glide", 15.0, 2.67, 0.4585) with { StoredWingOnlyLd = 29.8 }) with { CandidateId = "v2" };
            var card = RequirementScorecard.Evaluate(brief, now.ReqVersionId, now, old);
            Equal((null, "Wing-only L/D of v1: " + words), (card.Comparison!.DeltaLdPercent, card.Comparison.LdNotCompared));
            string context = RequirementScorecard.FormatSolverContext(RequirementScorecard.Evaluate(brief, old.ReqVersionId, old), old);
            Equal(true, !context.Contains("LD=", StringComparison.Ordinal) && !context.Contains("0.0088", StringComparison.Ordinal)
                && context.Contains(" CD=Unavailable_induced_drag_left_out ", StringComparison.Ordinal), context);

            // The goal scorecard: no verdict and no rank, and the cell says why.
            var goals = new RevisionGoalTargets("Brief", MinCruiseGlideLd: 20);
            var report = RevisionGoalScorecard.Compare(goals, [Wing("v1") with { CruiseGlideLd = stored.WingOnlyLd, CruiseGlideNotAssessed = stored.DragReason }, Wing("v2") with { CruiseGlideLd = 29.8 }]);
            Equal(">= 20.0 | " + words + " Informational | 29.8 Met", Shown(report, "cruise_ld"));

            // The record keeps its bytes: the names in the project file and the stored values do not change.
            string json = JsonSerializer.Serialize(stored, CamelCase);
            Equal(true, json.Contains("\"wingOnlyLd\":56.5", StringComparison.Ordinal) && json.Contains("\"cd\":0.00881", StringComparison.Ordinal)
                && !json.Contains("stored", StringComparison.OrdinalIgnoreCase) && !json.Contains("dragReason", StringComparison.OrdinalIgnoreCase), json);

            // An answer that was written from it is not repeated, to a person or to a model.
            var turn = new NotebookTurnRecord("t", DateTimeOffset.UnixEpoch, "ai-translation", null, "v1", ["The wing glides at 56.5."]);
            var session = new NotebookSessionRecord("s", "", DateTimeOffset.UnixEpoch, [], [turn, turn with { CandidateId = "v2" }], [old, now], [], "");
            Equal("Not shown: this answer used a lift-to-drag ratio that left out the induced drag", NotebookRecords.ShownBody(session, turn));
            Equal("The wing glides at 56.5.", NotebookRecords.ShownBody(session, session.Turns[1]));
        });

        Check("TvR2_NotebookEnvelope_ADefaultGivesNoPass", () =>
        {
            Equal("<= 840.0 mm (default) | 840.0 mm | Info", Clause(Brief("mass: 85 kg @stated;", "max_span: <= 840 mm hard @defaulted(\"live wing\");"), "envelope.max_span"));
            Equal("~ 10.08 (default) | 10.08 | Info", Clause(Brief("mass: 85 kg @stated;", "target_ar: ~ 10.08 soft(0.85) @defaulted(\"live wing\");"), "envelope.target_ar"));
            Equal("<= 840.0 mm | 840.0 mm | Pass", Clause(Brief("mass: 85 kg @stated;", "max_span: <= 840 mm hard @stated;"), "envelope.max_span"));
        });

        Check("TvR2_NotebookContext_HoldsNoTakeoffDeltaAndNoZeroForAnUnsolvedPoint", () =>
        {
            var brief = Brief("mass: 85 kg @stated;", "max_span: <= 840 mm hard @stated;");
            var first = Candidate(Point("takeoff", 10.0, 7.5, 0.84));
            var second = Candidate(Point("takeoff", 11.0, 0.0, 0.0) with { UnavailableReason = "Unavailable — ANA-TEST: no solution" });
            string context = RequirementScorecard.FormatSolverContext(RequirementScorecard.Evaluate(brief, second.ReqVersionId, second, first), second, first);
            Equal(false, context.Contains("delta_takeoff", StringComparison.Ordinal), context);
            Equal(true, context.Contains("op=takeoff speed=11.0 kn status=Unavailable\n", StringComparison.Ordinal), context);
        });
    }

    private static RevisionSnapshotInput Wing(string label) => new(label, "", 840, 700, 10.08, 130, 52, 11);

    private static string Shown(RevisionGoalScorecardReport report, string metricId)
    {
        var row = report.Rows.Single(r => r.MetricId == metricId);
        return string.Join(" | ", [row.TargetDisplay, .. row.Cells.Select(c => $"{c.FormattedValue} {c.Status}")]);
    }

    private static string Top(RevisionGoalScorecardReport report) =>
        Regex.Match(report.PlainEnglishSummary, @"(\S+) is top-ranked").Groups[1].Value;

    private static RevisionGoalTargets Goals(string envelope, string objective = "") => RevisionGoalTargets.FromFoilReq2(FoilReq2Parser.Parse(
        Source("2.0", "mass: 85 kg @stated;", envelope, objective, "stiffness {\n    construction: skin_over_core @defaulted;\n    laminate: ud-sm-carbon-135 @defaulted;\n    scope: \"sizing-only-not-structural-signoff\";\n  }")).Document!);

    private static FoilReqDocument Brief(string rider, string envelope, string objective = "") =>
        FoilReqParser.Parse(Source("1.0", rider, envelope, objective, "")).Document!;

    private static string Source(string version, string rider, string envelope, string objective, string block) => $$"""
        foilreq "{{version}}" {
          brief { discipline: wingfoil-surf; skill: advanced; }
          rider { {{rider}} }
          water { kind: salt @stated; temp: 15 C @stated; depth_ref: 0.45 m @stated; }
          envelope { {{envelope}} }
          {{block}}
          {{(objective.Length == 0 ? "" : $"objectives {{ {objective} }}")}}
        }
        """;

    private static CandidateOperatingPointSummary Point(string id, double knots, double alpha, double cl) =>
        new(id, knots, alpha, cl, 0.02, null, null, null, 5e5, null, null, null, null, 0.0, null, null, true, "vlm-strip/1" + CandidateOperatingPointSummary.TrefftzDragMark, null, 1.0);

    private static CandidateIterationRecord Candidate(params CandidateOperatingPointSummary[] points) =>
        NotebookRecords.CreateCandidateRecord(1, "00000000-0000-0000-0000-000000000001",
            new CandidateIntentDelta(new string('0', 64), 0.84, 0.07, 0.4, 0.11, 0, 0, 0, "cfdw-surf-118", "cfdw-surf-105", []),
            new string('0', 64), nameof(GeometryStatus.Certified), null, points);

    private static string? Clause(FoilReqDocument brief, string id, params CandidateOperatingPointSummary[] points)
    {
        var candidate = Candidate(points);
        return RequirementScorecard.Evaluate(brief, candidate.ReqVersionId, candidate).Clauses.SingleOrDefault(c => c.ClauseId == id) is { } c
            ? $"{c.TargetDisplay} | {c.ActualDisplay} | {c.Status}" : null;
    }
}
