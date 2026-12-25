using System.Text.RegularExpressions;
using CfdWorkbench.Core.Assistant;
using CfdWorkbench.Core.Explain;
using CfdWorkbench.Core.Studio;
using static CfdWorkbench.Core.Tests.IdentityTests;

namespace CfdWorkbench.Core.Tests;

internal static class ExplainAndScorecardTests
{
    private static readonly Regex InternalRuleIdRegex = new(
        @"\b[A-Z]{2,}-\d[A-Za-z0-9-]*",
        RegexOptions.CultureInvariant);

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
            if (report.GapCountsByRevision["r3"] != 0)
                throw new InvalidOperationException($"Expected r3 to close all gaps, got {report.GapCountsByRevision["r3"]}");

            var lint = Lab01CopyLint.CheckText(report.PlainEnglishSummary);
            if (!lint.Passed)
                throw new InvalidOperationException("Scorecard summary failed LAB copy lint: " + report.PlainEnglishSummary);
            if (!report.PlainEnglishSummary.Contains("r3 is top-ranked", StringComparison.Ordinal))
                throw new InvalidOperationException("Expected r3 to be top-ranked in summary: " + report.PlainEnglishSummary);
        });
    }
}
