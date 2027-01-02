using System.Diagnostics;
using System.Diagnostics.Metrics;
using System.Text;
using CfdWorkbench.Core;
using CfdWorkbench.Core.Assistant;
using CfdWorkbench.Core.WingDesign;

namespace CfdWorkbench.Analysis.WingDesign;

internal static class WingDesignTelemetry
{
    public const string SourceName = "CfdWorkbench.Analysis.WingDesign";
    public const string Version = "1.0.0";

    public static readonly ActivitySource ActivitySource = new(SourceName, Version);
    public static readonly Meter Meter = new(SourceName, Version);

    public static readonly Counter<long> StrategizeRuns = Meter.CreateCounter<long>("wing.strategize.runs");
    public static readonly Histogram<double> StrategizeDurationMs = Meter.CreateHistogram<double>("wing.strategize.duration_ms", "ms");
    public static readonly Counter<long> GoalSeekRuns = Meter.CreateCounter<long>("wing.goalseek.runs");
    public static readonly Counter<long> GoalSeekEvaluations = Meter.CreateCounter<long>("wing.goalseek.evaluations");
    public static readonly Histogram<double> GoalSeekDurationMs = Meter.CreateHistogram<double>("wing.goalseek.duration_ms", "ms");
}

internal sealed record ArchetypeBlueprint(
    string Title,
    string Summary,
    string RootProfileId,
    string MidProfileId,
    string TipProfileId,
    double RootThicknessRatio,
    double MidThicknessRatio,
    double TipThicknessRatio,
    PlanformOutline PlanformOutline,
    ArchFamily ArchFamily,
    double ArchAngleDeg,
    double SweepQuarterChordDeg,
    double WashoutDeg,
    double TipChordScale,
    string[] CitedRuleIds);

/// <summary>
/// T1 offline deterministic rule- and envelope-grounded multi-section wing strategist (<c>FR-149</c>, <c>AI-01</c>).
/// Zero network calls, zero LLM dependency, deterministic across Windows x64 and ARM64.
/// </summary>
public sealed class OfflineWingStrategist
{
    private readonly CatalogEnvelopeEvaluator envelopeEvaluator;

    public OfflineWingStrategist(CatalogEnvelopeEvaluator? envelopeEvaluator = null)
    {
        this.envelopeEvaluator = envelopeEvaluator ?? new CatalogEnvelopeEvaluator();
    }

    public WingStrategyReport Strategize(
        WingDesignBrief brief,
        int candidateCount = 3,
        int stationCount = 3,
        int seed = 42,
        CancellationToken cancellation = default)
    {
        ArgumentNullException.ThrowIfNull(brief);
        if (candidateCount is < 2 or > 4)
            throw new ContractError("WING-STRATEGY-INVALID", "Candidate count must be between 2 and 4.");
        if (stationCount is not (3 or 4))
            throw new ContractError("WING-STRATEGY-INVALID", "Station count must be 3 or 4.");

        using var activity = WingDesignTelemetry.ActivitySource.StartActivity("wing.strategize");
        var sw = Stopwatch.StartNew();

        var blueprints = BlueprintsFor(brief);

        var candidates = new List<WingStrategyCandidateRecord>(candidateCount);
        for (int i = 0; i < blueprints.Count && candidates.Count < candidateCount; i++)
        {
            cancellation.ThrowIfCancellationRequested();
            var bp = blueprints[i];
            var candidate = CompileArchetype(
                brief: brief,
                title: bp.Title,
                summary: bp.Summary,
                strategistTier: "T1",
                rootProfileId: bp.RootProfileId,
                midProfileId: bp.MidProfileId,
                tipProfileId: bp.TipProfileId,
                rootThicknessRatio: bp.RootThicknessRatio,
                midThicknessRatio: bp.MidThicknessRatio,
                tipThicknessRatio: bp.TipThicknessRatio,
                planformOutline: bp.PlanformOutline,
                archFamily: bp.ArchFamily,
                archAngleDeg: bp.ArchAngleDeg,
                sweepDeg: bp.SweepQuarterChordDeg,
                washoutDeg: bp.WashoutDeg,
                tipChordScale: bp.TipChordScale,
                stationCount: stationCount,
                citedRuleIds: bp.CitedRuleIds,
                cancellation: cancellation);
            candidates.Add(candidate);
        }

        sw.Stop();
        string strategyHash = ComputeStrategyHash(brief.BriefBlake3, "T1", "offline-deterministic", seed, candidates);

        WingDesignTelemetry.StrategizeRuns.Add(1, new KeyValuePair<string, object?>("tier", "T1"));
        WingDesignTelemetry.StrategizeDurationMs.Record(sw.Elapsed.TotalMilliseconds, new KeyValuePair<string, object?>("tier", "T1"));
        activity?.SetTag("tier", "T1");
        activity?.SetTag("candidates", candidates.Count);

        return new WingStrategyReport(
            SchemaVersion: WingReportModels.CurrentSchemaVersion,
            ArtifactKind: WingReportModels.StrategyArtifactKind,
            StrategyBlake3: strategyHash,
            BriefBlake3: brief.BriefBlake3,
            Brief: brief,
            StrategistTier: "T1",
            StrategistMode: "offline-deterministic",
            Seed: seed,
            RulebookVersion: DesignPrincipleRulebook.RulebookVersion,
            FallbackDisclosed: false,
            FallbackReason: null,
            Candidates: candidates,
            WallMs: sw.Elapsed.TotalMilliseconds);
    }

    internal WingStrategyCandidateRecord CompileArchetype(
        WingDesignBrief brief,
        string title,
        string summary,
        string strategistTier,
        string rootProfileId,
        string midProfileId,
        string tipProfileId,
        double rootThicknessRatio,
        double midThicknessRatio,
        double tipThicknessRatio,
        PlanformOutline planformOutline,
        ArchFamily archFamily,
        double archAngleDeg,
        double sweepDeg,
        double washoutDeg,
        double tipChordScale,
        int stationCount,
        IReadOnlyList<string> citedRuleIds,
        CancellationToken cancellation)
    {
        cancellation.ThrowIfCancellationRequested();

        // Ground each station profile in CatalogEnvelopeEvaluator (refuses LINK entries with WING-CATALOG-LINK-FORBIDDEN).
        var rootEnv = envelopeEvaluator.EvaluateById(rootProfileId, cancellation);
        var midEnv = envelopeEvaluator.EvaluateById(midProfileId, cancellation);
        var tipEnv = envelopeEvaluator.EvaluateById(tipProfileId, cancellation);

        double rootTc = rootThicknessRatio > 0 ? rootThicknessRatio : Math.Clamp(rootEnv.ThicknessRatio, 0.06, 0.18);
        double midTc = midThicknessRatio > 0 ? midThicknessRatio : Math.Clamp(midEnv.ThicknessRatio, 0.06, 0.16);
        double tipTc = tipThicknessRatio > 0 ? tipThicknessRatio : Math.Clamp(tipEnv.ThicknessRatio, 0.055, 0.14);
        if (brief.TargetRootThicknessPercent is { } targetRootTcPct && double.IsFinite(targetRootTcPct))
        {
            double requestedRootTc = Math.Clamp(targetRootTcPct / 100.0, 0.065, 0.16);
            if (strategistTier == "T1" || rootThicknessRatio <= 0)
            {
                double scale = rootTc > 1e-4 ? requestedRootTc / rootTc : 1.0;
                rootTc = requestedRootTc;
                midTc = Math.Clamp(midTc * (0.5 + 0.5 * scale), 0.06, 0.15);
            }
        }
        double effectiveWashoutDeg = strategistTier == "T1" && brief.TargetWashoutDeg is { } targetWashout && double.IsFinite(targetWashout)
            ? Math.Clamp(targetWashout, -5.0, 1.0)
            : washoutDeg;

        var rules = DesignPrincipleRulebook.ValidateCitations(citedRuleIds);
        if (rules.Count < 3)
            throw new ContractError("WING-RULE-UNKNOWN", "Each wing archetype must cite at least 3 valid K3D-* design principles.");

        ValidateLab01Copy(title, "archetype title");
        ValidateLab01Copy(summary, "archetype summary");

        var stations = BuildStations(stationCount, rootProfileId, midProfileId, tipProfileId, rootTc, midTc, tipTc);
        double rootChord = brief.EstimatedRootChordM, span = brief.MaxSpanM;
        double takeoffChord = 52_000 * brief.Water.Nu / brief.OperatingTargets[0].SpeedMps;
        double minTipChord = Math.Max(TipChord.MinimumMeters(rootChord), takeoffChord);
        if (minTipChord > rootChord)
            throw new ContractError("WING-STRATEGY-INVALID", "The root chord cannot accommodate the minimum takeoff tip chord.");
        double tipChord = Math.Clamp(brief.EstimatedTipChordM * tipChordScale, minTipChord, rootChord);
        var ratios = (brief.StatedLimits ?? []).Where(l => l.Kind == WingLimitKind.TipChordRatio).ToArray();
        // The scale of an archetype does not take the tip over a stated share of the root chord.
        double taper = Math.Clamp(tipChord / rootChord, ratios.Where(l => l.Relation is WingLimitRelation.Above or WingLimitRelation.AtLeast).Select(l => l.Value / 100 + 0.001).DefaultIfEmpty(0).Max(),
            ratios.Where(l => l.Relation is WingLimitRelation.Below or WingLimitRelation.AtMost).Select(l => l.Value / 100 - 0.001).DefaultIfEmpty(1).Min());
        // The sheared ellipse closes to its own tip chord. A stated one that it misses is named as given way.
        bool ownTip = planformOutline == PlanformOutline.ShearedEllipse;
        if (ownTip) (taper, tipChord) = (ShearedEllipse.TipShare, ShearedEllipse.TipShare * rootChord);

        // Each of the other outlines turns into the tip too, in every new wing. A replayed council has no stated limits, not even an empty list, and keeps its wings.
        bool turns = brief.StatedLimits is not null && !ownTip, turning = false;
        // Round tip sets both corners alike, so it serves every brief that does not name one edge alone. Its radius is the largest that fits, so a stated least one that it misses fits no other way.
        bool bothCorners = brief.StatedRounding is null or { Leading: true, Trailing: true };

        string slug = WingReportModels.SanitizeSlug(title);
        double cornersMm = 1000 * ((brief.StatedRounding?.LeadingMinMm ?? 0) + (brief.StatedRounding?.TrailingMinMm ?? 0)) / 1000;
        MultiSectionWingSpec Spec() => new(
            WingName: title,
            SpanMeters: span,
            RootChordMeters: rootChord,
            TipChordMeters: tipChord,
            PlanformOutline: planformOutline,
            ArchFamily: archFamily,
            ArchAngleDeg: archAngleDeg,
            SweepQuarterChordDeg: sweepDeg,
            WashoutDeg: effectiveWashoutDeg,
            Stations: stations,
            TeThicknessMm: brief.TeFloorMm,
            AllowThinTeOverride: brief.AllowThinTeOverride,
            ThinTeOverrideReason: brief.ThinTeOverrideReason,
            CornerLeMeters: turning && bothCorners ? null : Corner(brief.StatedRounding?.Leading, brief.StatedRounding?.LeadingMinMm),
            CornerTeMeters: turning && bothCorners ? null : Corner(brief.StatedRounding?.Trailing, brief.StatedRounding?.TrailingMinMm))
        { TurnsTip = turning, LeastTipChordMeters = LeastTip() };
        // A corner without a stated radius takes 30 % of the tip chord, or less where the rails of the outline leave no room for it. A stated one is the least.
        double cornerShare = 0.3;
        double? Corner(bool? asked, double? leastMm) => ownTip ? leastMm / 1000 : asked == true && cornerShare > 0 ? Math.Min(Math.Max(cornerShare * EndChord(), (leastMm ?? 0) / 1000), 0.48 * EndChord()) : null;
        double? LeastTip() => turning ? Math.Max(LeastStatedTip(brief.StatedLimits, rootChord), bothCorners ? 0 : cornersMm / 1000 / 0.96) : null;
        double EndChord() => LeastTip() is { } least ? TipTurn.ChordMeters(planformOutline, rootChord, tipChord, least) : tipChord;
        MultiSectionSeedResult Emit()
        {
            while (true)
            {
                cancellation.ThrowIfCancellationRequested();
                try { return MultiSectionRecipeSeeder.EmitFoilDsl(Spec()); }
                catch (ContractError error) when (!ownTip && brief.StatedRounding is not null && cornerShare > 0 && error.Reason?.Contains("tip corner radii do not fit", StringComparison.Ordinal) == true) 
                {
                    // Under 5 % nobody sees a rounding. Such an outline ends in edges that run across the flow, and the wing says that its tip is not rounded.
                    cornerShare = cornerShare > 0.05 ? cornerShare * 0.8 : 0;
                }
            }
        }

        // The area is that of the built wing: each outline fills another share of span times root chord, and a rounded tip takes a
        // little off. The share is measured on the first wing, and the second is built to the size that holds the stated ranges.
        var seeded = Emit();
        // simplify: only a brief of the Studio or of the command line is sized so. A replayed council keeps the size and the hashes that it had.
        SizeIt();
        if (turns)
        {
            // The size is that of the drawn outline. The turn takes up to a hundredth of its area, or three where the tip is wide, and all chords grow by that share:
            // area and span stay. Where a stated size leaves no room for it, the turned wing is sized by itself.
            var drawn = (Span: span, Root: rootChord, Tip: tipChord, seeded.AreaSquareMeters, Missed: RecipeSize.Missed(brief.StatedLimits, WingEstimates.From(seeded.FoilDslBytes, "recipe", 0)));
            (turning, cornerShare) = (true, 0.3);
            seeded = Emit();
            for (int pass = 0; pass < 3 && Math.Abs(drawn.AreaSquareMeters / seeded.AreaSquareMeters - 1) > 1e-5; pass++)
            {
                double share = drawn.AreaSquareMeters / seeded.AreaSquareMeters;
                (rootChord, tipChord) = (share * rootChord, share * tipChord);
                seeded = Emit();
            }
            if (RecipeSize.Missed(brief.StatedLimits, WingEstimates.From(seeded.FoilDslBytes, "recipe", 0)).Any(m => m.Relation != WingLimitRelation.About && !drawn.Missed.Any(k => k.Kind == m.Kind)))
            {
                (span, rootChord, tipChord) = (drawn.Span, drawn.Root, drawn.Tip);
                seeded = Emit();
                SizeIt();
            }
            tipChord = BuiltTip(seeded);
        }
        void SizeIt()
        {
            for (int pass = 0; brief.StatedLimits is not null && pass < 3; pass++)
            {
                double fill = seeded.AreaSquareMeters / (span * rootChord);
                var fit = RecipeSize.Of(brief, fill, taper);
                if (pass > 0 && Math.Abs(fit.RootMeters - rootChord) < 2e-6 && Math.Abs(fit.SpanMeters - span) < 2e-6) break;
                (span, rootChord) = (fit.SpanMeters, fit.RootMeters);
                tipChord = ownTip ? taper * rootChord : Math.Clamp(Math.Max(taper * rootChord, cornersMm / 1000 / 0.96), Math.Min(Math.Max(TipChord.MinimumMeters(rootChord), takeoffChord), rootChord), rootChord);
                seeded = Emit();
            }
        }
        IReadOnlyList<WingGaveWay> gaveWay = RecipeSize.Missed(brief.StatedLimits, WingEstimates.From(seeded.FoilDslBytes, "recipe", 0));
        bool sharp = TipCornerState.Of(seeded.FoilDslBytes) is not { Shape: not "sharp" };
        if (!sharp && MissedRadius(brief.StatedRounding, TipCornerState.Of(seeded.FoilDslBytes)!) is { } radius) gaveWay = [.. gaveWay, radius];
        var chunks = WingReportModels.ChunkBytes(seeded.FoilDslBytes);
        string candidateId = Identity.Blake3(Encoding.UTF8.GetBytes($"{slug}:{seeded.SourceBlake3}"))[..16];

        return new WingStrategyCandidateRecord(
            CandidateSlug: slug,
            CandidateId: candidateId,
            ArchetypeTitle: title,
            StrategistTier: strategistTier,
            DesignSummary: summary,
            Stations: stations,
            PlanformOutline: planformOutline,
            ArchFamily: archFamily,
            SpanMeters: span,
            RootChordMeters: rootChord,
            TipChordMeters: tipChord,
            SweepQuarterChordDeg: ownTip ? Math.Round(ShearedEllipse.SweepDeg(rootChord, 0.5 * span), 1) : sweepDeg,
            ArchAngleDeg: archFamily == ArchFamily.CrestedGull ? WingArch.GullAngleDeg : archAngleDeg,
            WashoutDeg: effectiveWashoutDeg,
            TeThicknessMm: brief.TeFloorMm,
            ManufacturingProvenance: seeded.ManufacturingProvenance,
            ManufacturingCheck: seeded.ManufacturingCheck,
            CitedRuleIds: rules.Select(r => r.RuleId).ToArray(),
            RuleCitations: rules,
            SourceBlake3: seeded.SourceBlake3,
            SurfaceHash: seeded.SurfaceHash,
            FoilDslBase64Chunks: chunks,
            GeometryCertified: true) { GaveWay = gaveWay.Count > 0 ? gaveWay : null, TipStaysSharp = brief.StatedRounding is not null && sharp };
    }

    /// <summary>A stated least corner radius that the built tip does not reach. Like a tip that stays sharp, it is named and blocks no wing.</summary>
    private static WingGaveWay? MissedRadius(WingRoundingRequest? asked, TipCornerState built) =>
        new[] { (Least: asked?.LeadingMinMm, Built: 1000 * (built.LeadingRadiusMeters ?? 0)), (Least: asked?.TrailingMinMm, Built: 1000 * (built.TrailingRadiusMeters ?? 0)) }
            .Where(edge => edge.Least > edge.Built + 1e-3).OrderBy(edge => edge.Built - edge.Least).Select(edge => new WingGaveWay(WingLimitKind.TipRadius, WingLimitRelation.AtLeast, edge.Least!.Value, Math.Round(edge.Built, 1), Wish: true)).FirstOrDefault();

    private static double BuiltTip(MultiSectionSeedResult wing) => WingEstimates.From(wing.FoilDslBytes, "recipe", 0).TipChordBeforeRoundingMeters;

    /// <summary>The tip chord under which the turn of the tip does not go: the largest that a person states as a least one or as "about".</summary>
    private static double LeastStatedTip(IReadOnlyList<WingLimit>? limits, double rootChord) => (limits ?? [])
        .Where(l => l.Kind is WingLimitKind.TipChord or WingLimitKind.TipChordRatio && l.Relation is not (WingLimitRelation.Below or WingLimitRelation.AtMost))
        .Select(l => l.Kind == WingLimitKind.TipChord ? (l.Value + (l.Relation == WingLimitRelation.About ? 0 : 0.3)) / 1000 : (l.Value / 100 + (l.Relation == WingLimitRelation.About ? 0 : 0.001)) * rootChord)
        .DefaultIfEmpty(0).Max();

    internal static string ComputeStrategyHash(
        string briefBlake3,
        string tier,
        string mode,
        int seed,
        IReadOnlyList<WingStrategyCandidateRecord> candidates)
    {
        var payload = new Dictionary<string, object?>
        {
            ["briefBlake3"] = briefBlake3,
            ["tier"] = tier,
            ["mode"] = mode,
            ["seed"] = seed,
            ["rulebook"] = DesignPrincipleRulebook.RulebookVersion,
            ["candidates"] = candidates.Select(c => (object)new Dictionary<string, object?>
            {
                ["slug"] = c.CandidateSlug,
                ["sourceBlake3"] = c.SourceBlake3,
                ["surfaceHash"] = c.SurfaceHash
            }).ToList()
        };
        return Identity.Blake3(Encoding.UTF8.GetBytes(Jcs.Write(payload)));
    }

    private static IReadOnlyList<SpanStationSpec> BuildStations(
        int stationCount,
        string rootId,
        string midId,
        string tipId,
        double rootTc,
        double midTc,
        double tipTc)
    {
        if (stationCount == 3)
        {
            return
            [
                new SpanStationSpec("root", 0.0, rootId, rootTc),
                new SpanStationSpec("55%", 0.55, midId, midTc),
                new SpanStationSpec("tip", 1.0, tipId, tipTc)
            ];
        }

        double shoulderTc = 0.55 * rootTc + 0.45 * midTc;
        return
        [
            new SpanStationSpec("root", 0.0, rootId, rootTc),
            new SpanStationSpec("25%", 0.25, rootId, shoulderTc),
            new SpanStationSpec("65%", 0.65, midId, midTc),
            new SpanStationSpec("tip", 1.0, tipId, tipTc)
        ];
    }

    private static void ValidateLab01Copy(string text, string fieldName)
    {
        var lint = Lab01CopyLint.CheckText(text);
        if (!lint.Passed)
            throw new ContractError("LAB-01", $"Forbidden claim '{lint.Violations[0].Snippet}' in {fieldName}.");
    }

    /// <summary>The recipes of a brief in their order: those of its discipline, and first the outline that its words ask for.</summary>
    private static IReadOnlyList<ArchetypeBlueprint> BlueprintsFor(WingDesignBrief brief)
    {
        var blueprints = SelectBlueprints(DisciplinePresets.ResolvePurpose(brief.Discipline).Preset.Id);
        // The words of the person choose this outline, and it stands first.
        if (WingOutlineWords.AsksForShearedEllipse(brief.RawUserPrompt)) blueprints = [ShearedEllipseWing, .. blueprints];
        // A person who asks for a gull gets one in every wing whose tips droop. Every other brief keeps the arch of its recipe.
        if (WingArch.AsksForGull(brief.RawUserPrompt)) blueprints = [.. blueprints.Select(b => b.ArchFamily == ArchFamily.Gull ? b with { ArchFamily = ArchFamily.CrestedGull } : b)];
        return blueprints;
    }

    /// <summary>The recipe that is not offered where the words bring the ellipse: the last of the three of its discipline.</summary>
    public static string PlaceOfTheEllipse(WingDesignBrief brief) => SelectBlueprints(DisciplinePresets.ResolvePurpose(brief.Discipline).Preset.Id)[2].Title;

    /// <summary>The sections of the first wing that a brief gives, from root to tip, with the thickness of the recipe. A brief that states a root thickness changes it, and then it is null.</summary>
    public static (string Root, string Middle, string Tip, (double Root, double Middle, double Tip)? ThicknessPercent) SectionsOfTheFirstWing(WingDesignBrief brief)
    {
        var first = BlueprintsFor(brief)[0];
        return (first.RootProfileId, first.MidProfileId, first.TipProfileId, brief.TargetRootThicknessPercent is null ? (100 * first.RootThicknessRatio, 100 * first.MidThicknessRatio, 100 * first.TipThicknessRatio) : null);
    }

    /// <summary>The name of the wing that the words for a sheared ellipse bring.</summary>
    public const string ShearedEllipseSlug = "sheared-ellipse-carve";

    // The arch angle of -4.6 degrees puts the tips 8 % of the half span below the root. The human chose it as the default (2027-01-01).
    private static readonly ArchetypeBlueprint ShearedEllipseWing = new(
        "Sheared Ellipse Carve",
        "Elliptical chords on a near-straight trailing edge, so that the leading edge alone sweeps back in a curve, with a small rounded tip and drooped tips.",
        "cfdw-surf-118", "cfdw-surf-105", "cfdw-tip-ramp-084",
        0.118, 0.105, 0.084,
        PlanformOutline.ShearedEllipse, ArchFamily.Gull, -4.6, 0, -0.60, 1.00,
        ["K3D-SEC-02", "K3D-SEC-05", "K3D-PLAN-01", "K3D-PLAN-04", "K3D-ARCH-02", "K3D-TWIST-01"]);

    private static IReadOnlyList<ArchetypeBlueprint> SelectBlueprints(string presetId) => presetId switch
    {
        "downwind" =>
        [
            new(
                "Elliptical Droop Glide",
                "Elliptical downwind wing with drooped tips, pairing a 34% c root spar section, cambered cruise bucket, and low-Re tip ramp.",
                "cfdw-glide-root-115", "cfdw-surf-105", "cfdw-tip-ramp-084",
                0.115, 0.100, 0.084,
                PlanformOutline.Elliptical, ArchFamily.Gull, -4.0, 3.5, -0.30, 1.50,
                ["K3D-SEC-01", "K3D-SEC-07", "K3D-PLAN-01", "K3D-ARCH-02", "K3D-MFG-01"]),
            new(
                "Reflex Surf-Hybrid Glide",
                "High-aspect reflex outline with mild anhedral, cambered mid-section and gentle tip recovery.",
                "cfdw-surf-118", "cfdw-surf-105", "cfdw-tip-ramp-084",
                0.118, 0.102, 0.084,
                PlanformOutline.ReflexHighAspect, ArchFamily.Anhedral, -3.5, 3.0, -0.4, 1.75,
                ["K3D-SEC-02", "K3D-SEC-08", "K3D-PLAN-03", "K3D-ARCH-01", "K3D-TWIST-02"]),
            new(
                "Bell Droop Endurance",
                "Prandtl bell-loaded downwind wing with drooped tips, wider tip chord margin, and inboard-first washout.",
                "cfdw-dw-105", "cfdw-surf-105", "cfdw-tip-ramp-084",
                0.110, 0.100, 0.084,
                PlanformOutline.Bell, ArchFamily.Gull, -4.5, 4.0, -0.4, 1.90,
                ["K3D-SEC-05", "K3D-PLAN-02", "K3D-PLAN-04", "K3D-TWIST-01", "K3D-MFG-01"]),
            new(
                "Low-Moment Speed Glide",
                "Elliptical low-pitching-moment layout tuned for compact fuselage trim and higher cruise speeds.",
                "cfdw-glide-root-115", "cfdw-dw-105", "cfdw-race-085",
                0.115, 0.095, 0.085,
                PlanformOutline.Elliptical, ArchFamily.Anhedral, -3.0, 2.5, -0.4, 1.40,
                ["K3D-SEC-08", "K3D-SEC-09", "K3D-ARCH-01", "K3D-MFG-01"])
        ],
        "surf" =>
        [
            new(
                "Surf Droop Carve",
                "Swept surf wing with inflected and drooped tips for banked turns.",
                "cfdw-surf-118", "cfdw-surf-105", "cfdw-tip-ramp-084",
                0.118, 0.102, 0.084,
                PlanformOutline.SweptInflectedSurf, ArchFamily.Gull, -4.6, 4.8, -0.60, 1.00,
                ["K3D-SEC-01", "K3D-SEC-09", "K3D-ARCH-02", "K3D-TWIST-01", "K3D-MFG-01"]),
            new(
                "Moustache Rail Carver",
                "Compound surf arch with inboard dihedral and drooped tips for rail-to-rail turns.",
                "cfdw-glide-root-115", "cfdw-dw-092", "cfdw-tip-ramp-084",
                0.115, 0.094, 0.084,
                PlanformOutline.MoustacheSurf, ArchFamily.Moustache, -4.5, 4.0, -0.55, 1.00,
                ["K3D-SEC-07", "K3D-PLAN-02", "K3D-ARCH-01", "K3D-MFG-01"]),
            new(
                "Tapered Pocket Cruiser",
                "Tapered surf wing with flat arch and thicker mid section for smooth low-speed wave recovery.",
                "cfdw-surf-118", "naca-63-412", "cfdw-dw-092",
                0.118, 0.108, 0.092,
                PlanformOutline.Tapered, ArchFamily.Flat, 0.0, 2.0, -0.50, 1.04,
                ["K3D-SEC-02", "K3D-SEC-05", "K3D-TWIST-01", "K3D-MFG-01"]),
            new(
                "Fast Reef Point",
                "Low-drag surf layout pairing 11.5% root spar section with 8.2% low-Cm0 mid section.",
                "cfdw-glide-root-115", "cfdw-speed-082", "cfdw-race-085",
                0.115, 0.084, 0.085,
                PlanformOutline.Elliptical, ArchFamily.Anhedral, -4.0, 3.5, -0.40, 0.98,
                ["K3D-SEC-08", "K3D-ARCH-01", "K3D-TWIST-02", "K3D-MFG-01"])
        ],
        "wingfoil-freeride" =>
        [
            new(
                "Freeride Droop All-Round",
                "Balanced freeride wing with drooped tips, combining forgiving takeoff lift, mid cruise bucket, and clean tip ramp.",
                "cfdw-glide-root-115", "cfdw-surf-105", "cfdw-tip-ramp-084",
                0.115, 0.102, 0.084,
                PlanformOutline.LowSweepHighCamber, ArchFamily.Gull, -4.0, 2.0, -0.40, 1.00,
                ["K3D-SEC-01", "K3D-SEC-02", "K3D-ARCH-02", "K3D-TWIST-01", "K3D-MFG-01"]),
            new(
                "Dihedral Cruiser",
                "Mild positive-dihedral freeride planform favoring steady roll tracking and predictable jibe transitions.",
                "cfdw-surf-118", "cfdw-dw-092", "cfdw-tip-ramp-084",
                0.118, 0.092, 0.084,
                PlanformOutline.Tapered, ArchFamily.Dihedral, 2.5, 2.5, -0.60, 1.04,
                ["K3D-SEC-05", "K3D-ARCH-01", "K3D-TWIST-01", "K3D-MFG-01"]),
            new(
                "Fast Bell Freeride",
                "Bell-loaded freeride wing using low-Cm0 mid section and subtle outer anhedral for higher cruise speed.",
                "cfdw-glide-root-115", "cfdw-speed-082", "cfdw-race-085",
                0.115, 0.085, 0.085,
                PlanformOutline.Bell, ArchFamily.Anhedral, -3.0, 4.0, -0.40, 0.96,
                ["K3D-SEC-08", "K3D-PLAN-02", "K3D-TWIST-02", "K3D-MFG-01"]),
            new(
                "Laminar Bucket Cruiser",
                "NACA 63-series mid-span paired with clean-room root and bubble-ramp tip.",
                "cfdw-dw-105", "naca-63-210", "cfdw-tip-ramp-084",
                0.110, 0.098, 0.084,
                PlanformOutline.Elliptical, ArchFamily.Flat, 0.0, 3.0, -0.50, 1.00,
                ["K3D-SEC-02", "K3D-SEC-04", "K3D-SEC-07", "K3D-MFG-01"])
        ],
        "pump" =>
        [
            new(
                "High-AR Bell Pump",
                "Bell spanload pump wing reducing root bending while maintaining low-Re tip attachment at pumping cadence.",
                "cfdw-glide-root-115", "cfdw-dw-105", "cfdw-tip-ramp-084",
                0.118, 0.102, 0.084,
                PlanformOutline.Bell, ArchFamily.Gull, -3.5, 3.0, -0.60, 0.96,
                ["K3D-SEC-01", "K3D-SEC-07", "K3D-PLAN-02", "K3D-ARCH-02", "K3D-MFG-01"]),
            new(
                "Low-Sweep Dock-Start",
                "Low-sweep pump foil pairing a thick root spar section with cambered mid-span and mild washout.",
                "cfdw-surf-118", "cfdw-dw-092", "cfdw-tip-ramp-084",
                0.118, 0.094, 0.084,
                PlanformOutline.LowSweepHighCamber, ArchFamily.Flat, 0.0, 2.0, -0.45, 1.02,
                ["K3D-SEC-01", "K3D-PLAN-01", "K3D-TWIST-01", "K3D-MFG-01"]),
            new(
                "Low-Pitch-Trim Pump",
                "Tapered pump layout lowering front-wing pitching moment to limit stabilizer trim drag on short fuselages.",
                "cfdw-glide-root-115", "cfdw-speed-082", "cfdw-tip-ramp-084",
                0.115, 0.088, 0.084,
                PlanformOutline.Tapered, ArchFamily.Anhedral, -2.5, 3.5, -0.50, 1.00,
                ["K3D-SEC-08", "K3D-PLAN-03", "K3D-TWIST-02", "K3D-MFG-01"]),
            new(
                "Swept Pump Endurance",
                "Swept elliptical pump foil balancing root stiffness and steady mid-span efficiency.",
                "cfdw-dw-105", "naca-64-210", "cfdw-tip-ramp-084",
                0.112, 0.096, 0.084,
                PlanformOutline.Elliptical, ArchFamily.Anhedral, -3.0, 5.0, -0.55, 0.98,
                ["K3D-PLAN-04", "K3D-TWIST-03", "K3D-SEC-05", "K3D-MFG-01"])
        ],
        "wingfoil-race" =>
        [
            new(
                "Straight Median Speed",
                "Zero-sweep race wing with an 11.5% spar section, 8.2% mid section and 7.5% tip.",
                "cfdw-glide-root-115", "cfdw-speed-082", "cfdw-race-075",
                0.115, 0.082, 0.075,
                PlanformOutline.StraightMedian, ArchFamily.Anhedral, -2.5, 0.0, -0.35, 1.00,
                ["K3D-SEC-01", "K3D-SEC-08", "K3D-TWIST-02", "K3D-PLAN-01", "K3D-MFG-01"]),
            new(
                "Bell Race Anhedral",
                "Bell-loaded race wing with thin 8.5% mid/tip sections and restrained washout to avoid negative tip lift.",
                "cfdw-dw-105", "cfdw-race-085", "cfdw-tip-ramp-084",
                0.105, 0.085, 0.080,
                PlanformOutline.Bell, ArchFamily.Anhedral, -5.0, 4.0, -0.6, 0.96,
                ["K3D-SEC-02", "K3D-PLAN-02", "K3D-TWIST-02", "K3D-ARCH-01", "K3D-MFG-01"]),
            new(
                "Droop Course Race",
                "Course-racing wing with drooped tips, combining flat mast root with outer anhedral and NACA 66-series cavitation margin.",
                "cfdw-glide-root-115", "naca-66-209", "cfdw-speed-082",
                0.112, 0.088, 0.082,
                PlanformOutline.Tapered, ArchFamily.Gull, -4.0, 2.5, -0.35, 1.02,
                ["K3D-SEC-02", "K3D-SEC-09", "K3D-ARCH-02", "K3D-MFG-01"]),
            new(
                "Pure Speed Taper",
                "Tapered high-speed profile stack prioritizing thin low-drag bucket and positive outer-panel lift.",
                "cfdw-race-085", "cfdw-speed-082", "cfdw-race-075",
                0.095, 0.082, 0.075,
                PlanformOutline.Tapered, ArchFamily.Flat, 0.0, 3.0, -0.5, 1.00,
                ["K3D-SEC-05", "K3D-SEC-08", "K3D-TWIST-02", "K3D-MFG-01"])
        ],
        _ =>
        [
            new(
                "Modular Droop Multi-Section",
                "General three-station wing with drooped tips, balancing 34% c root spar thickness, cruise bucket, and tip ramp.",
                "cfdw-glide-root-115", "cfdw-dw-092", "cfdw-tip-ramp-084",
                0.115, 0.092, 0.084,
                PlanformOutline.Bell, ArchFamily.Gull, -4.5, 3.5, -0.55, 0.98,
                ["K3D-SEC-01", "K3D-SEC-07", "K3D-ARCH-02", "K3D-MFG-01"]),
            new(
                "Elliptical Speed Hybrid",
                "Elliptical planform with low-Cm0 speed mid section and gentle anhedral.",
                "cfdw-glide-root-115", "cfdw-speed-082", "cfdw-tip-ramp-084",
                0.115, 0.084, 0.084,
                PlanformOutline.Elliptical, ArchFamily.Anhedral, -3.5, 3.0, -0.40, 1.00,
                ["K3D-SEC-02", "K3D-SEC-08", "K3D-PLAN-01", "K3D-TWIST-02"]),
            new(
                "Tapered Flat All-Rounder",
                "Straightforward tapered wing with flat arch and progressive washout for predictable handling.",
                "cfdw-dw-105", "cfdw-surf-105", "cfdw-dw-092",
                0.110, 0.100, 0.090,
                PlanformOutline.Tapered, ArchFamily.Flat, 0.0, 3.0, -0.60, 1.02,
                ["K3D-SEC-05", "K3D-PLAN-03", "K3D-TWIST-01", "K3D-MFG-01"]),
            new(
                "Swept NACA Bucket",
                "Swept NACA 63-series wing balancing mid-span cavitation bucket and outer-panel lift margin.",
                "cfdw-glide-root-115", "naca-63-210", "cfdw-race-085",
                0.115, 0.098, 0.085,
                PlanformOutline.Elliptical, ArchFamily.Anhedral, -3.0, 4.5, -0.50, 1.00,
                ["K3D-SEC-02", "K3D-PLAN-04", "K3D-TWIST-02", "K3D-MFG-01"])
        ]
    };
}
