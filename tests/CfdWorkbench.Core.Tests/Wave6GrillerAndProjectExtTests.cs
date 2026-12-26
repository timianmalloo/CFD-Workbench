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
    }
}
