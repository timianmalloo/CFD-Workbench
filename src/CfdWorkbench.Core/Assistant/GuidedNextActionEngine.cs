using System.Globalization;

namespace CfdWorkbench.Core.Assistant;

/// <summary>
/// Tier-0 deterministic 0-token guidance engine (spec-guided-ai-assistant §A5–A7).
/// Inspects an accepted FoilDSL wing and latest local analysis status to produce ranked,
/// LAB-01-clean priority next steps and anchored Area 2 CAD contextual tooltip cards,
/// strictly respecting UX-17 cross-area verb ownership.
/// </summary>
public static class GuidedNextActionEngine
{
    public static GuideContextSnapshot InspectContext(
        byte[] sourceBytes,
        string acceptedId,
        string surfaceHash,
        bool hasFreshAnalysis = false,
        bool hasTakeoffEvaluation = false,
        string? latestRunKey = null)
    {
        ArgumentNullException.ThrowIfNull(sourceBytes);
        var parsed = FoilSource.Parse(sourceBytes);
        if (!parsed.IsParsed || parsed.Definition is not { Kind: "foil" } def)
            throw new ContractError(parsed.Diagnostics.FirstOrDefault()?.Code ?? "DSL-PATCH");

        var est = WingEstimates.From(sourceBytes, "accepted", 0);
        double minTip = TipChord.MinimumMeters(est.RootChordMeters);

        var preliminary = new GuideContextSnapshot(
            AcceptedId: acceptedId ?? "",
            SurfaceHash: surfaceHash ?? parsed.SurfaceHash ?? "",
            FoilDslVersion: def.Version,
            TipMode: def.Tip,
            SpanMeters: est.SpanMeters,
            OverallSpanMeters: est.OverallSpanMeters,
            AreaSquareMeters: est.AreaSquareMeters,
            AspectRatio: est.AspectRatio,
            RootChordMeters: est.RootChordMeters,
            TipChordMeters: est.TipChordMeters,
            MinTipChordMeters: minTip,
            HasFreshAnalysis: hasFreshAnalysis,
            HasTakeoffEvaluation: hasTakeoffEvaluation,
            LatestRunKey: latestRunKey,
            OpenHintCount: 0);

        int count = BuildNextActions(preliminary).Count;
        return preliminary with { OpenHintCount = count };
    }

    public static IReadOnlyList<NextActionHint> BuildNextActions(GuideContextSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        var hints = new List<NextActionHint>();
        int rank = 1;

        double tipChordMm = snapshot.TipChordMeters * 1000.0;
        double minTipMm = snapshot.MinTipChordMeters * 1000.0;

        if (!string.Equals(snapshot.TipMode, "rounded", StringComparison.OrdinalIgnoreCase))
        {
            hints.Add(new NextActionHint(
                HintId: "tip-round-flat",
                PriorityRank: rank++,
                Title: "Check tip chord and round flat wing tips",
                WhyText: string.Create(CultureInfo.InvariantCulture,
                    $"Current wing uses FoilDSL {snapshot.FoilDslVersion} with flat tips (tip chord {tipChordMm:0.0} mm vs {minTipMm:0.0} mm floor). Vertical G1 tip tangents and a rounded cap upgrade cleanly to FoilDSL 4.2."),
                TargetArea: "Cad",
                TargetControlId: "prop:tip-radius",
                StarterAiPrompt: "Make the tip rounder",
                CanDoWithAi: true));
        }
        else if (tipChordMm < minTipMm + 3.0)
        {
            hints.Add(new NextActionHint(
                HintId: "verify-tip-chord",
                PriorityRank: rank++,
                Title: "Verify tip chord margin above floor",
                WhyText: string.Create(CultureInfo.InvariantCulture,
                    $"Tip chord is {tipChordMm:0.0} mm against the {minTipMm:0.0} mm structural floor. Review tip radius and planform taper before manufacturing export."),
                TargetArea: "Cad",
                TargetControlId: "prop:tip-chord",
                StarterAiPrompt: null,
                CanDoWithAi: false));
        }

        if (!snapshot.HasFreshAnalysis)
        {
            hints.Add(new NextActionHint(
                HintId: "stale-analysis-refresh",
                PriorityRank: rank++,
                Title: "Run local VLM and strip evaluation in Area 3 Analysis",
                WhyText: "Local aerodynamic and cavitation screening results are missing or stale for this revision. Switch to Area 3 Analysis to compute lift, drag, and -Cp_min.",
                TargetArea: "Analysis",
                TargetControlId: "rail:analysis",
                StarterAiPrompt: null,
                CanDoWithAi: false));
        }

        if (!snapshot.HasTakeoffEvaluation)
        {
            hints.Add(new NextActionHint(
                HintId: "check-takeoff-speed",
                PriorityRank: rank++,
                Title: "Review low-speed lift and section camber for earlier takeoff",
                WhyText: string.Create(CultureInfo.InvariantCulture,
                    $"Wing area is {snapshot.AreaSquareMeters * 1e4:0.0} cm² at AR {snapshot.AspectRatio:0.00}. Tuning section camber can lower takeoff speed while keeping span and AR fixed."),
                TargetArea: "Cad",
                TargetControlId: "prop:sections",
                StarterAiPrompt: "I need more lift at lower speeds for earlier takeoff — adjust the profile while keeping the span and AR",
                CanDoWithAi: true));
        }

        hints.Add(new NextActionHint(
            HintId: "tune-ar-or-sweep",
            PriorityRank: rank++,
            Title: "Adjust aspect ratio or leading/trailing rail sweep",
            WhyText: string.Create(CultureInfo.InvariantCulture,
                $"Current AR is {snapshot.AspectRatio:0.00} at {snapshot.SpanMeters * 1000.0:0.0} mm span. Explore AR hold policies or sweep changes with live Before->After diffs."),
            TargetArea: "Cad",
            TargetControlId: "prop:ar",
            StarterAiPrompt: "Make the AR 10",
            CanDoWithAi: true));

        hints.Add(new NextActionHint(
            HintId: "queue-experiment-sweep",
            PriorityRank: rank++,
            Title: "Configure a multipoint speed-angle sweep in Area 4 Experiment",
            WhyText: "Once geometry is checked, switch to Area 4 Experiment to compare takeoff and high-speed drop operating points together.",
            TargetArea: "Experiment",
            TargetControlId: "rail:experiment",
            StarterAiPrompt: null,
            CanDoWithAi: false));

        hints.Add(new NextActionHint(
            HintId: "review-cad-export",
            PriorityRank: rank++,
            Title: "Inspect watertight STEP, STL, or 3MF geometry in Area 7 Export",
            WhyText: "When planform, tips, and local physics checks meet your targets, open Area 7 Export to check closure and write manufacturing files.",
            TargetArea: "Export",
            TargetControlId: "rail:export",
            StarterAiPrompt: null,
            CanDoWithAi: false));

        return hints;
    }

    public static IReadOnlyList<ContextualTooltipCard> BuildTooltipCards(
        GuideContextSnapshot snapshot,
        IReadOnlyList<NextActionHint> hints)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(hints);

        var cards = new List<ContextualTooltipCard>();
        foreach (var hint in hints)
        {
            if (hint.TargetArea != "Cad" && hint.TargetControlId != "rail:analysis")
                continue;

            string askWhy = hint.HintId switch
            {
                "tip-round-flat" => "What does a vertical G1 tip tangent and rounded tip cap change on my tip chord, overall span, and VLM analysis?",
                "check-takeoff-speed" => "How does higher section camber affect takeoff speed and 22 kn cavitation margin while holding span and AR?",
                "tune-ar-or-sweep" => "How do Hold Span, Hold Area, and Hold Root Chord trade off span, area, and takeoff speed when changing AR?",
                _ => $"Why is '{hint.Title}' prioritized for revision {snapshot.AcceptedId}?"
            };

            cards.Add(new ContextualTooltipCard(
                TargetControlId: hint.TargetControlId,
                HintId: hint.HintId,
                Title: hint.Title,
                WhyText: hint.WhyText,
                StarterAiPrompt: hint.StarterAiPrompt,
                AskWhyPrompt: askWhy));
        }
        return cards;
    }
}
