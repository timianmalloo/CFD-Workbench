using System.Text.RegularExpressions;
using CfdWorkbench.Core.Assistant;
using CfdWorkbench.Core.Explain;
using CfdWorkbench.Core.Studio;
using CfdWorkbench.Core.WingDesign;
using static CfdWorkbench.Core.Tests.IdentityTests;

namespace CfdWorkbench.Core.Tests;

internal static class Wave6GrillerAndProjectExtTests
{
    private static readonly Regex InternalRuleIdRegex = new(
        @"\b[A-Z]{2,}-\d[A-Za-z0-9-]*",
        RegexOptions.CultureInvariant);

    public static void Run()
    {
        Check("Wave6_NativeProject_AcceptsCfdwAndLegacyCfdwJson_RejectsNonProjectExtensions", () =>
        {
            Equal(".cfdw", NativeProject.Extension);
            Equal(".cfdw.json", NativeProject.LegacyExtension);
            Equal("foil.cfdw", NativeProject.SuggestedFileName);

            Equal(true, NativeProject.IsProjectPath("wing.cfdw"));
            Equal(true, NativeProject.IsProjectPath("D:\\Foils\\Maui90.CFDW"));
            Equal(true, NativeProject.IsProjectPath("D:\\Foils\\legacy.cfdw.json"));
            Equal(true, NativeProject.IsProjectPathOrdinal("D:\\Foils\\wing.cfdw"));
            Equal(true, NativeProject.IsProjectPathOrdinal("D:\\Foils\\wing.cfdw.json"));
            Equal(false, NativeProject.IsProjectPathOrdinal("D:\\Foils\\wing.CFDW"));
            Equal(false, NativeProject.IsProjectPath("wing.foil"));
            Equal(false, NativeProject.IsProjectPath("wing.json"));
            Equal(false, NativeProject.IsProjectPath("wing.txt"));
            Equal(false, NativeProject.IsProjectPath(""));
            Equal(false, NativeProject.IsProjectPath(null));

            Equal("D:\\Foils\\wing", NativeProject.StripProjectExtension("D:\\Foils\\wing.cfdw"));
            Equal("D:\\Foils\\wing", NativeProject.StripProjectExtension("D:\\Foils\\wing.cfdw.json"));
            Equal("D:\\Foils\\wing.foil", NativeProject.StripProjectExtension("D:\\Foils\\wing.foil"));
        });

        // FR-204. The optimizer's "Review parameter tradeoffs" hands every refusal code to the griller, whose aspect-ratio match reads
        // the word "deflection". The person reads the code as a recorded finding and nothing about aspect ratio.
        Check("Wave6_InfeasibleParameterGriller_OptimizerStiffnessRefusal_IsAFindingNotAnAspectRatioConflict", () =>
        {
            var request = new WingBriefRequest("wingfoil-surf", 882.9, null, null, [12.6, 18.0], 0.5, 0.9, 0.09, Taper: 0.4);
            var without = InfeasibleParameterGriller.BuildPlan(InfeasibleParameterGriller.FromWingBrief(request, failures: []));
            var with = InfeasibleParameterGriller.BuildPlan(InfeasibleParameterGriller.FromWingBrief(request, failures: ["OPT-STIFFNESS-DEFLECTION"]));
            Equal(without.DiagnosisSummary, with.DiagnosisSummary);
            Equal(System.Text.Json.JsonSerializer.Serialize(without.Questions), System.Text.Json.JsonSerializer.Serialize(with.Questions));
            Equal("Recorded gate findings (1): OPT-STIFFNESS-DEFLECTION", with.ResidualNotes.Except(without.ResidualNotes).Single());
        });

        Check("Wave6_InfeasibleParameterGriller_IdentifiesConflicts_UsesSuggestedBadge_AndPassesCopyGuards", () =>
        {
            var input = new InfeasibleGrillInput(
                Discipline: "wingfoil-surf",
                RiderMassKg: 90.0,
                GearMassKg: 8.0,
                MaxSpanMm: 950.0,
                TargetAreaCm2: 650.0,
                MinAspectRatio: 8.5,
                MaxAspectRatio: 11.0,
                TakeoffSpeedKnots: 10.5,
                CruiseSpeedKnots: 15.0,
                TopSpeedKnots: 22.0,
                SubmergenceMeters: 0.40,
                RootThicknessPercent: 10.5,
                TipTaperRatio: 0.22,
                WashoutDeg: -2.4,
                FailureSummaries: ["outer-panel tip-lift negative at 22 kn", "AR 13.88 exceeds target window"]);

            var plan = InfeasibleParameterGriller.BuildPlan(input);
            Equal(true, plan.Questions.Count >= 3, $"expected >= 3 questions, got {plan.Questions.Count}");
            Equal(true, plan.Questions.Any(q => q.Parameter == InfeasibleParameterKind.TargetAreaCm2), "area question present");
            Equal(true, plan.Questions.Any(q => q.Parameter == InfeasibleParameterKind.MaxSpanMm), "span/AR question present");
            Equal(true, plan.Questions.Any(q => q.Parameter == InfeasibleParameterKind.TipTaperRatio), "tip taper question present");

            var allStrings = new List<string> { plan.Headline, plan.DiagnosisSummary };
            allStrings.AddRange(plan.ResidualNotes);
            foreach (var q in plan.Questions)
            {
                allStrings.Add(q.Title);
                allStrings.Add(q.CurrentValueText);
                allStrings.Add(q.WhyItConflicts);
                allStrings.Add(q.TradeoffSummary);
                Equal(true, q.Options.Any(o => o.BadgeLabel == "Suggested"), $"question {q.QuestionId} has Suggested option");
                foreach (var opt in q.Options)
                {
                    allStrings.Add(opt.Label);
                    allStrings.Add(opt.FormattedValue);
                    allStrings.Add(opt.ExpectedEffect);
                    if (opt.BadgeLabel is not null)
                        allStrings.Add(opt.BadgeLabel);
                }
            }

            foreach (string text in allStrings)
            {
                var lint = Lab01CopyLint.CheckText(text);
                if (!lint.Passed)
                    throw new InvalidOperationException($"Griller copy failed LAB-01: '{text}'");
                if (text.Contains("Grill-Me", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException($"Griller copy contains forbidden token Grill-Me: '{text}'");
                foreach (Match m in InternalRuleIdRegex.Matches(text))
                {
                    if (m.Value is "UTF-8" or "SHA-256") continue;
                    throw new InvalidOperationException($"Griller copy leaked internal ID '{m.Value}' in: '{text}'");
                }
            }

            // Selecting all Suggested options resolves the high-CL, high-AR, and low-Re_tip conflicts.
            var suggestedChoices = plan.Questions
                .Select(q =>
                {
                    var s = q.Options.First(o => o.BadgeLabel == "Suggested");
                    return new InfeasibleGrillChoice(q.QuestionId, q.Parameter, s.NumericValue);
                })
                .ToArray();

            var adj = InfeasibleParameterGriller.CompileAdjustment(input, suggestedChoices);
            Equal(0, adj.RemainingConflictWarnings.Count, string.Join(" | ", adj.RemainingConflictWarnings));
            Equal(true, adj.WingSlashCommand.StartsWith("/wing council ", StringComparison.Ordinal));
            Equal(true, adj.RevisedRequest.TargetAreaM2 > 0.065);
            Equal(true, adj.RevisedRequest.Taper >= 0.26);

            // Deliberately forcing tiny area (400 cm2) at 9 kn takeoff produces a residual conflict warning.
            var badChoices = new[]
            {
                new InfeasibleGrillChoice("q-area-takeoff", InfeasibleParameterKind.TargetAreaCm2, 400.0),
                new InfeasibleGrillChoice("q-takeoff", InfeasibleParameterKind.TakeoffSpeedKnots, 9.0)
            };
            var badAdj = InfeasibleParameterGriller.CompileAdjustment(input, badChoices);
            Equal(true, badAdj.RemainingConflictWarnings.Count > 0, "expected residual stall warning for 400 cm2 at 9 kn");
        });

        Check("Wave6_InfeasibleParameterGriller_FromFoilReq2AndWingBrief_ExtractRiderAndGearMass", () =>
        {
            const string dsl = """
                foilreq "2.0" {
                  brief {
                    discipline: wingfoil-surf;
                    skill: advanced;
                  }
                  rider {
                    mass: 85 kg @stated;
                    foil_mass: 7.8 kg @stated;
                  }
                  water {
                    kind: salt @stated;
                    temp: 22 C @stated;
                    depth_ref: 0.45 m @stated;
                  }
                  envelope {
                    target_area: ~ 720 cm2 soft(0.9) @stated;
                    target_ar: >= 8.5 hard @stated;
                    target_ar: <= 11.0 hard @stated;
                  }
                  objectives {
                    takeoff_speed: <= 11 kn high @stated;
                    cavitation_ceiling: >= 21 kn hard @stated;
                  }
                }
                """;
            var parsed = FoilReq2Parser.Parse(dsl);
            Equal(true, parsed.IsValid);
            var fromDoc = InfeasibleParameterGriller.FromFoilReq2(parsed.Document!, ["council veto on outer tip lift"], preferImperialDisplay: true);
            Equal(85.0, fromDoc.RiderMassKg);
            Equal(7.8, fromDoc.GearMassKg);
            var planImp = InfeasibleParameterGriller.BuildPlan(fromDoc);
            Equal(true, planImp.DiagnosisSummary.Contains("lb", StringComparison.Ordinal) || planImp.ResidualNotes[0].Contains("lb", StringComparison.Ordinal));

            var req = new WingBriefRequest("wingfoil-surf", null, 85.0, 7.8, [11.0, 15.0, 21.0], 0.45, 0.90, 0.072, Taper: 0.25);
            var fromReq = InfeasibleParameterGriller.FromWingBrief(req, null, ["infeasible"]);
            Equal(85.0, fromReq.RiderMassKg);
            Equal(7.8, fromReq.GearMassKg);
        });

        Check("Wave6_InfeasibleParameterGriller_ATypedBrief_SendsItsFlagsAndTheChangesOnly", () =>
        {
            const string dsl = """
                foilreq "2.0" {
                  brief { discipline: wingfoil-surf; skill: advanced; }
                  rider { mass: 91 kg @stated; }
                  water { kind: salt @stated; temp: 22 C @stated; }
                  envelope { max_span: <= 951 mm hard @stated; }
                }
                """;
            var parsed = FoilReq2Parser.Parse(dsl);
            Equal(true, parsed.IsValid, parsed.ErrorMessage ?? "");
            var typed = new StudioWingBriefArgs(SpeedsKn: [16, 17.5], FuselageMm: 640);
            var standing = WingBriefCompiler.Compile(new WingBriefRequest("surf", null, 91, null, [16, 17.5], MaxSpanM: 0.951) { StatedSpeedsKn = [16, 17.5] });
            var input = InfeasibleParameterGriller.FromFoilReq2(TypedBrief.Over(parsed.Document!, typed), ["cavitation at top speed"], standing: standing, typed: typed);
            Equal(16.0, input.TakeoffSpeedKnots);
            Equal(17.5, input.TopSpeedKnots);
            Equal(Math.Round(standing.TargetAreaM2 * 1e4, 1), input.TargetAreaCm2!.Value);
            Equal(true, input.NotStated.Contains(nameof(InfeasibleGrillInput.TargetAreaCm2)) && !input.NotStated.Contains(nameof(InfeasibleGrillInput.MaxSpanMm)), string.Join(",", input.NotStated));
            foreach (var q in InfeasibleParameterGriller.BuildPlan(input).Questions)
                Equal(q.Parameter != InfeasibleParameterKind.MaxSpanMm, q.CurrentValueText.Contains("Workbench default", StringComparison.Ordinal), q.CurrentValueText);

            StudioWingBriefArgs Sent(params InfeasibleGrillChoice[] choices)
            {
                var answer = InfeasibleParameterGriller.CompileAdjustment(input, choices);
                var command = (StudioSlashCommand.Wing)StudioSlashCommandParser.Parse(answer.WingSlashCommand).Command!;
                Equal(System.Text.Json.JsonSerializer.Serialize(answer.RevisedRequest.Typed), System.Text.Json.JsonSerializer.Serialize(command.Brief), "the command in the record gives the flags that were run");
                return command.Brief!;
            }
            var same = Sent();
            Equal("16,17.5", string.Join(",", same.SpeedsKn!));
            Equal(true, same is { FuselageMm: 640, MassKg: null, LoadN: null, MaxSpanM: null, TargetAreaM2: null, DepthM: null, Taper: null, Discipline: null }, "nothing that nobody typed: " + same);
            var faster = Sent(new InfeasibleGrillChoice("q", InfeasibleParameterKind.TopSpeedKnots, 20), new("a", InfeasibleParameterKind.TargetAreaCm2, 800));
            Equal("16,20", string.Join(",", faster.SpeedsKn!));
            Equal(true, Math.Abs(faster.TargetAreaM2!.Value - 0.08) < 1e-9);
            // What the person accepts is what is sent, beside the usual sizes too.
            foreach (double span in new[] { 1700.0, 300.0 }) Equal(span / 1000, Sent(new InfeasibleGrillChoice("q", InfeasibleParameterKind.MaxSpanMm, span)).MaxSpanM!.Value);
            Equal(0.3, Sent(new InfeasibleGrillChoice("q", InfeasibleParameterKind.TargetAreaCm2, 3000)).TargetAreaM2!.Value);
            var other = InfeasibleParameterGriller.CompileAdjustment(input, [], "max span 1700 mm");
            Equal(true, other.RevisedRequest.MaxSpanM == 1.7 && other.SummaryLine.Contains("1700 mm", StringComparison.Ordinal), other.SummaryLine + " | " + other.WingSlashCommand);
            Equal("15,17.5", string.Join(",", Sent(new InfeasibleGrillChoice("q", InfeasibleParameterKind.TakeoffSpeedKnots, 15)).SpeedsKn!));
        });

        Check("Wave8_InfeasibleParameterGriller_NoSelfContradictory950Cm2Loop_JointSpanArAndRoundTrippedLevers", () =>
        {
            // Exact reproduction of 2026-12-28 smoke-test sequences 3–8 (workbench-audit.jsonl):
            // 1. After round-1 grilling applied Area = 950 cm2, Span = 950 mm, Taper = 0.28, TopSpeed = 18 kn,
            //    cavitation rationales containing "low lift coeff" and "positive lift" MUST NOT re-trigger q-area-takeoff
            //    or suggest "Raise target area to 950 cm2" when Current is already 950 cm2!
            var postRound1Req = new WingBriefRequest(
                Discipline: "surf",
                LoadN: null,
                MassKg: 90.0,
                KitKg: 8.0,
                SpeedsKn: [10.0, 17.5, 21.0],
                DepthM: 0.40,
                MaxSpanM: 0.95,
                TargetAreaM2: 0.095,
                Taper: 0.28,
                TargetWashoutDeg: -0.8,
                TargetRootThicknessPercent: 10.5);
            var postRound1Compiled = WingBriefCompiler.Compile(postRound1Req with { SpeedsKn = [10.0, 14.0, 18.0] });
            var cavFindingsWithLiftWord = new[]
            {
                "cavitation · The mid-span station margin at top speed is -0.02042 against 0 to cut peak suction at the low lift coeff.",
                "cavitation · Tip cavitation margin violates zero threshold while outer panel still carries positive lift."
            };

            var round2Input = InfeasibleParameterGriller.FromWingBrief(postRound1Req, postRound1Compiled, cavFindingsWithLiftWord);
            // Evaluated speeds from compiled.OperatingTargets (18 kn) and round-tripped WashoutDeg (-0.8) must win over pre-clamped 21 kn / hardcoded -1.5!
            Equal(18.0, round2Input.TopSpeedKnots);
            Equal(-0.8, round2Input.WashoutDeg);

            var round2Plan = InfeasibleParameterGriller.BuildPlan(round2Input);
            Equal(false, round2Plan.Questions.Any(q => q.Parameter == InfeasibleParameterKind.TargetAreaCm2),
                "At 950 cm2 with cavitation-only failures containing 'lift', q-area-takeoff must NOT re-prompt area!");
            var spanQ = round2Plan.Questions.Single(q => q.Parameter == InfeasibleParameterKind.MaxSpanMm);
            Equal("span-keep", spanQ.DefaultOptionId);
            Equal(true, round2Plan.Questions.Any(q => q.Parameter == InfeasibleParameterKind.RootThicknessPercent),
                "Cavitation failure at sufficient area must offer RootThicknessPercent cavitation-relief question.");

            // Every question whose DefaultOptionId != "*-keep" must propose a Suggested value strictly distinct from Current!
            foreach (var q in round2Plan.Questions)
            {
                var suggestedOpt = q.Options.First(o => o.BadgeLabel == "Suggested");
                if (!suggestedOpt.OptionId.EndsWith("-keep", StringComparison.Ordinal))
                {
                    var keepOpt = q.Options.FirstOrDefault(o => o.OptionId.EndsWith("-keep", StringComparison.Ordinal));
                    if (keepOpt is not null && !(Math.Abs(suggestedOpt.NumericValue - keepOpt.NumericValue) >= 1e-4))
                        throw new InvalidOperationException($"Question {q.QuestionId} emitted self-contradictory Suggested == Current ({suggestedOpt.NumericValue}).");
                }
            }

            // 2. Unitless span ("a span of ~950 would be ideal") + separated higher-AR cap ("higher AR if possible once not above 11")
            //    must extract both 950 mm span AND AR ~10.6 (<= 11), adjusting Area = b^2 / AR (~850 cm2) so Span and AR do not conflict!
            var base800 = new InfeasibleGrillInput(
                Discipline: "surf",
                RiderMassKg: 90.0,
                GearMassKg: 8.0,
                MaxSpanMm: 883.0,
                TargetAreaCm2: 800.0,
                MinAspectRatio: 8.5,
                MaxAspectRatio: 11.0,
                TakeoffSpeedKnots: 10.0,
                TopSpeedKnots: 21.0,
                TipTaperRatio: 0.28);
            var jointAdj = InfeasibleParameterGriller.CompileAdjustment(
                base800,
                [],
                "i would rather a higher AR if possible once not above 11, also a span of ~950 would be ideal");
            Equal(true, Math.Abs(jointAdj.RevisedRequest.MaxSpanM!.Value - 0.95) < 1e-6,
                $"Expected 0.95 m span from unitless 'span of ~950', got {jointAdj.RevisedRequest.MaxSpanM}");
            double jointAr = (0.95 * 0.95) / jointAdj.RevisedRequest.TargetAreaM2!.Value;
            Equal(true, jointAr >= 10.2 && jointAr <= 11.0,
                $"Joint 'higher AR <= 11' + 'span ~950' must yield AR in [10.2, 11.0], got AR={jointAr:0.00} (area={jointAdj.RevisedRequest.TargetAreaM2 * 1e4:0} cm2)");
        });

        Check("Wave6_StudioSession_DecisionsAndAuditEntries_RoundTripCfdwAndExtractPriorContext", () =>
        {
            using var session = new AuthoringSession();
            session.Open(FoilSource.NewDefault(), "00000000-0000-4000-8000-000000000601", acceptIdInsertion: true);
            var snap = session.Snapshot();

            var decision = StudioRecords.CreateDecision(
                decisionKind: "council.run",
                outcome: "selected",
                prompt: "Design a 720 cm2 Maui surf wing for 90 kg rider + 8 kg gear",
                rationale: "Selected candidate cand-b2 after moderating outer-panel washout to -0.8 deg.",
                selectedCandidateSlug: "cand-b2",
                selectedArchetype: "MidAspectCarve",
                acceptedId: snap.AcceptedId,
                surfaceHash: snap.SurfaceHash,
                feasibleCount: 3,
                evaluatedCount: 4,
                participatingProviders: ["OpenAI", "Gemini", "Anthropic"],
                standingVetoes: ["tip-lift negative at 22 kn before washout moderation"],
                appliedRepairs: ["SetWashout(-0.8 deg)"],
                keyMetrics: [new StudioExplainScalarFact("Takeoff speed", 10.4, "kn", "goal-seek")]);

            var recAfterDecision = session.AppendStudioDecision(decision, "Maui Surf Wing Session");
            Equal(1, recAfterDecision.Decisions?.Count ?? 0);

            var audit = StudioRecords.CreateAuditEntry(
                sessionId: recAfterDecision.SessionId,
                sequence: 1,
                area: "studio",
                action: "council.run",
                outcome: "selected",
                summary: "Council selected cand-b2 (3 of 4 feasible).",
                projectId: session.ProjectId,
                revisionLabel: "r1",
                acceptedId: snap.AcceptedId,
                surfaceHash: snap.SurfaceHash,
                durationMs: 412.5,
                promptOrCommand: "/wing council Maui surf wing",
                findings: ["Applied SetWashout(-0.8 deg) repair"]);

            var recAfterAudit = session.AppendStudioAuditEntry(audit);
            Equal(1, recAfterAudit.Decisions?.Count ?? 0);
            Equal(1, recAfterAudit.AuditEntries?.Count ?? 0);

            byte[] cfdwBytes = session.SaveImage();
            session.AcknowledgeSaved(cfdwBytes);

            using var reopened = new AuthoringSession();
            reopened.Reopen(cfdwBytes);
            var restored = reopened.ReadStudioSession();
            Equal(true, restored is not null);
            Equal("Maui Surf Wing Session", restored!.Title);
            Equal(1, restored.Decisions?.Count ?? 0);
            Equal("cand-b2", restored.Decisions![0].SelectedCandidateSlug);
            Equal(1, restored.AuditEntries?.Count ?? 0);
            Equal("council.run", restored.AuditEntries![0].Action);

            var prior = StudioRecords.ExtractCouncilPriorContext(restored);
            Equal(true, prior is not null);
            Equal("selected", prior!.LastOutcome);
            Equal(1, prior.PriorStandingVetoes.Count);
            Equal(1, prior.PriorAppliedRepairs.Count);
        });
    }
}
