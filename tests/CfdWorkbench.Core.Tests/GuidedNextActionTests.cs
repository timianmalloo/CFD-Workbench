using System.Globalization;
using CfdWorkbench.Core.Assistant;
using static CfdWorkbench.Core.Tests.IdentityTests;

namespace CfdWorkbench.Core.Tests;

/// <summary>
/// W4 track D2 done-when 1: the Tier-0 next-action engine (GAI-01b, F3). Expected hints are committed literals; the snapshot
/// literals of the baseline are the spec's A3 numbers (GAI-04a, GAI-05a). Analysis freshness is an input, and a mutant that
/// ignores it (always fresh or always stale) changes a committed list.
/// </summary>
internal static class GuidedNextActionTests
{
    internal static void Run()
    {
        Check("GuidedNextActions_StaleAnalysisNearMinTip_RanksCheckTipChordFirst_SameSnapshotSameHints", NearMinimumFirst);
        Check("GuidedNextActions_Freshness_StaleRefresh_FreshTakeoff_NoRunFirstAnalysis_SharpTipDoWithAi", Freshness);
        Check("GuidedNextActions_SnapshotOfBaseline_SpecLiterals_Lab01Clean_OneTooltipPerHint", BaselineSnapshot);
    }

    private static GuideContextSnapshot Snapshot(string shape, double flatMeters, bool fresh, bool takeoff, string? run) =>
        new("rev-1", "hash-1", "4.3", shape, 0.012, 0.008, 0.9, 0.10791, 7.51, 0.12, flatMeters, 0.005, fresh, takeoff, run, 0);

    private static void Must(bool condition, string what)
    {
        if (!condition) throw new InvalidOperationException(what);
    }

    internal static string Describe(IReadOnlyList<NextActionHint> hints) => string.Join("|", hints.Select(h =>
        $"{h.PriorityRank}:{h.HintId}:{h.Title}:{h.TargetArea}:{h.TargetControlId}:{h.CanDoWithAi}"));

    private static void NearMinimumFirst()
    {
        var snapshot = Snapshot("radius", 0.0071, fresh: false, takeoff: false, run: "run-1");
        var hints = GuidedNextActions.Rank(snapshot);
        Equal("1:verify-tip-chord:Check tip chord:Cad:TipCornerChordInput:False|2:stale-analysis-refresh:Run analysis again:Analysis:AnalysisPanel:False",
            Describe(hints));
        Equal("The flat tip edge is 7.1 mm; the minimum is 5.0 mm.", hints[0].WhyText);
        Equal("The wing changed after the last analysis, so its results describe an older shape.", hints[1].WhyText);
        Equal(Describe(hints) + string.Join("|", hints.Select(h => h.WhyText)),
            Describe(GuidedNextActions.Rank(snapshot with { })) + string.Join("|", GuidedNextActions.Rank(snapshot with { }).Select(h => h.WhyText)));
    }

    private static void Freshness()
    {
        const double Flat = 0.09879;
        Equal("1:stale-analysis-refresh:Run analysis again:Analysis:AnalysisPanel:False",
            Describe(GuidedNextActions.Rank(Snapshot("radius", Flat, fresh: false, takeoff: false, run: "run-1"))));
        Equal("1:check-takeoff-speed:Check takeoff speed:Analysis:AnalysisPanel:False",
            Describe(GuidedNextActions.Rank(Snapshot("radius", Flat, fresh: true, takeoff: false, run: "run-1"))));
        Equal("", Describe(GuidedNextActions.Rank(Snapshot("radius", Flat, fresh: true, takeoff: true, run: "run-1"))));
        Equal("1:run-vlm-sweep:Run a first analysis:Analysis:AnalysisPanel:False",
            Describe(GuidedNextActions.Rank(Snapshot("radius", Flat, fresh: false, takeoff: false, run: null))));
        var sharp = GuidedNextActions.Rank(Snapshot("sharp", Flat, fresh: true, takeoff: true, run: "run-1"));
        Equal("1:tip-round-flat:Round the tip corners:Cad:TipCornerShapeControl:True", Describe(sharp));
        Equal("Make the tip rounder", sharp[0].StarterAiPrompt);
        // Stale outranks the tip shape, and the tip chord outranks both.
        Equal("1:stale-analysis-refresh:Run analysis again:Analysis:AnalysisPanel:False|2:tip-round-flat:Round the tip corners:Cad:TipCornerShapeControl:True",
            Describe(GuidedNextActions.Rank(Snapshot("sharp", Flat, fresh: false, takeoff: true, run: "run-1"))));
    }

    private static void BaselineSnapshot()
    {
        byte[] bytes = File.ReadAllBytes(GuidedScenarioTests.FixturePath);
        var s = GuidedNextActions.Snapshot(bytes, "r4", hasFreshAnalysis: false, hasTakeoffEvaluation: false, latestRunKey: null);
        string F(double value, string format) => value.ToString(format, CultureInfo.InvariantCulture);
        Equal("r4|4.3|radius|12.0|8.0|900.0|1079.1|7.51|120.0|98.79|5.00|False|False|",
            string.Join("|", s.AcceptedId, s.FoilDslVersion, s.TipCornerShape, F(s.LeadingCornerRadiusMeters * 1000, "0.0"),
                F(s.TrailingCornerRadiusMeters * 1000, "0.0"), F(s.SpanMeters * 1000, "0.0"), F(s.AreaSquareMeters * 1e4, "0.0"),
                F(s.AspectRatio, "0.00"), F(s.RootChordMeters * 1000, "0.0"), F(s.TipFlatEdgeMeters * 1000, "0.00"),
                F(s.MinTipChordMeters * 1000, "0.00"), s.HasFreshAnalysis, s.HasTakeoffEvaluation, s.LatestRunKey));
        // Invariants that do not use the engine: AR = b²/S, the hash is the parser's, the minimum is TipChord's.
        Must(Math.Abs(s.AspectRatio - s.SpanMeters * s.SpanMeters / s.AreaSquareMeters) < 1e-9 * s.AspectRatio, "AR = b²/S");
        Equal(FoilSource.Parse(bytes).SourceHash, s.SurfaceHash);
        Equal(TipChord.MinimumMeters(s.RootChordMeters), s.MinTipChordMeters);
        Equal("1:run-vlm-sweep:Run a first analysis:Analysis:AnalysisPanel:False", Describe(GuidedNextActions.Rank(s)));

        var every = new[] { "radius", "sharp", "round" }
            .SelectMany(shape => new[] { 0.006, 0.09879 }.SelectMany(flat => new[] { (false, false, (string?)null), (false, false, "r"), (true, false, "r") }
                .SelectMany(t => GuidedNextActions.Rank(Snapshot(shape, flat, t.Item1, t.Item2, t.Item3))))).ToArray();
        Equal("check-takeoff-speed,run-vlm-sweep,stale-analysis-refresh,tip-round-flat,verify-tip-chord",
            string.Join(",", every.Select(h => h.HintId).Distinct().Order(StringComparer.Ordinal)));
        foreach (var hint in every)
            foreach (string? text in new[] { hint.Title, hint.WhyText, hint.StarterAiPrompt })
                Must(Lab01CopyLint.CheckText(text).Passed, "LAB-01 clean: " + text);

        var hints = GuidedNextActions.Rank(Snapshot("sharp", 0.0071, fresh: false, takeoff: false, run: "run-1"));
        var cards = GuidedNextActions.Tooltips(hints);
        Equal(string.Join(",", hints.Select(h => h.HintId + "@" + h.TargetControlId)), string.Join(",", cards.Select(c => c.HintId + "@" + c.TargetControlId)));
        Equal("Why is \"Check tip chord\" a priority next step for this wing?", cards[0].AskWhyPrompt);
        Equal("Make the tip rounder", cards.Single(c => c.HintId == "tip-round-flat").StarterAiPrompt);
    }
}
