using System.Globalization;
using System.Text;
using CfdWorkbench.Core.Studio;
using CfdWorkbench.Core.WingDesign;

namespace CfdWorkbench.Core.Explain;

/// <summary>Parameter family adjusted in one step of an infeasible-candidate tradeoff walkthrough.</summary>
public enum InfeasibleParameterKind
{
    TargetAreaCm2 = 0,
    MaxSpanMm = 1,
    MaxAspectRatio = 2,
    TakeoffSpeedKnots = 3,
    TopSpeedKnots = 4,
    RootThicknessPercent = 5,
    WashoutDeg = 6,
    TipTaperRatio = 7,
    SubmergenceMeters = 8,
    OutlinePreset = 9
}

/// <summary>
/// One selectable option in an <see cref="InfeasibleGrillQuestion"/>.
/// Badge copy strictly uses <c>"Suggested"</c> or <c>"Keep current"</c> (zero superlative/forbidden tokens).
/// </summary>
public sealed record InfeasibleGrillOption(
    string OptionId,
    string Label,
    double NumericValue,
    string FormattedValue,
    string? BadgeLabel,
    string ExpectedEffect);

/// <summary>One physics-grounded parameter-tradeoff question presented to the designer.</summary>
public sealed record InfeasibleGrillQuestion(
    string QuestionId,
    InfeasibleParameterKind Parameter,
    string Title,
    string CurrentValueText,
    string UnitLabel,
    string WhyItConflicts,
    string TradeoffSummary,
    IReadOnlyList<InfeasibleGrillOption> Options,
    string DefaultOptionId,
    double MinCustomValue,
    double MaxCustomValue);

/// <summary>User-chosen numeric value (or free-text <c>"Other…"</c> override) for one <see cref="InfeasibleGrillQuestion"/>.</summary>
public sealed record InfeasibleGrillChoice(
    string QuestionId,
    InfeasibleParameterKind Parameter,
    double ChosenValue,
    string? CustomOverrideText = null);

/// <summary>
/// Pure input snapshot describing a candidate/brief that yielded zero feasible candidates or that the user
/// asked to review via <c>/grill</c> or <c>"Review parameter tradeoffs"</c>.
/// </summary>
public sealed record InfeasibleGrillInput(
    string Discipline = "wingfoil-surf",
    double RiderMassKg = 80.0,
    double GearMassKg = 7.5,
    double? MaxSpanMm = null,
    double? TargetAreaCm2 = null,
    double? MinAspectRatio = null,
    double? MaxAspectRatio = null,
    double? TakeoffSpeedKnots = null,
    double? CruiseSpeedKnots = null,
    double? TopSpeedKnots = null,
    double? SubmergenceMeters = null,
    double? RootThicknessPercent = null,
    double? TipTaperRatio = null,
    double? WashoutDeg = null,
    IReadOnlyList<string>? FailureSummaries = null,
    bool PreferImperialDisplay = false,
    WaterRecord? Water = null);

/// <summary>Ordered parameter-tradeoff walkthrough generated deterministically from physics bottlenecks.</summary>
public sealed record InfeasibleGrillPlan(
    string Headline,
    string DiagnosisSummary,
    IReadOnlyList<InfeasibleGrillQuestion> Questions,
    IReadOnlyList<string> ResidualNotes);

/// <summary>Compiled revised brief, slash command, before/after diff lines, custom goal/criterion overrides, and any remaining conflict warnings.</summary>
public sealed record InfeasibleGrillAdjustment(
    string SummaryLine,
    IReadOnlyList<string> BeforeAfterLines,
    WingBriefRequest RevisedRequest,
    string WingSlashCommand,
    IReadOnlyList<string> RemainingConflictWarnings,
    string? CustomGoalsAndCriteriaText = null,
    string? SelectedOutlinePresetId = null);

/// <summary>
/// Pure, deterministic, zero-I/O physics tradeoff advisor for infeasible or tight hydrofoil briefs (Wave 6 #3, Wave 7 #1/#5).
/// Computes pump-assisted takeoff lift capacity (~18% hand-wing vertical unweighting + dynamic heave release), aspect-ratio
/// vs span/area geometric compatibility, high-speed outer-strip washout/taper Reynolds margins, cavitation-speed thickness
/// tradeoffs, and free-text <c>"Other…"</c> goal and criterion overrides.
/// Note: Method names intentionally avoid <c>Begin*</c>, <c>Update*</c>, and <c>Apply*</c> prefixes (ArchitectureTests IL guard).
/// </summary>
public static class InfeasibleParameterGriller
{
    public const string OtherOptionId = "opt-other";

    private const double Gravity = 9.80665;
    private const double KnotsToMps = 0.5144444444444445;
    private const double PoundsPerKg = 2.2046226218487757;
    private const double PumpedLoadFactor = WingfoilOutlineCatalog.PumpedHandWingLoadFactor; // 0.82
    private const double SafeTakeoffClCeiling = 1.06;
    private const double HardTakeoffClCeiling = 1.32;
    private const double MinSafeTipReynolds = 58_000.0;

    public static InfeasibleGrillInput FromWingBrief(
        WingBriefRequest request,
        WingDesignBrief? compiled = null,
        IReadOnlyList<string>? failures = null,
        bool preferImperialDisplay = false)
    {
        ArgumentNullException.ThrowIfNull(request);
        double totalLoadN = compiled?.LoadN
            ?? request.LoadN
            ?? ((request.MassKg ?? 80.0) + (request.KitKg ?? 7.5)) * Gravity;
        double totalMassKg = totalLoadN / Gravity;
        double gearKg = request.KitKg ?? Math.Min(9.0, totalMassKg * 0.09);
        double riderKg = request.MassKg ?? Math.Max(40.0, totalMassKg - gearKg);

        var reqSpeeds = request.SpeedsKn.Where(s => double.IsFinite(s) && s > 0).OrderBy(s => s).ToArray();
        var compSpeeds = compiled?.OperatingTargets is { Count: > 0 } targets
            ? targets.Select(t => t.SpeedKn).Where(s => double.IsFinite(s) && s > 0).OrderBy(s => s).ToArray()
            : reqSpeeds;
        double takeoffKn = reqSpeeds.Length > 0 ? reqSpeeds[0] : (compSpeeds.Length > 0 ? compSpeeds[0] : 10.0);
        double topKn = compSpeeds.Length > 1 ? compSpeeds[^1] : (reqSpeeds.Length > 1 ? reqSpeeds[^1] : Math.Max(takeoffKn + 8.0, 20.0));
        if (topKn < takeoffKn + 2.0)   // the cruise lies at least 1 kn inside both
            topKn = Math.Max(takeoffKn + 6.0, reqSpeeds.Length > 1 ? reqSpeeds[^1] : 20.0);
        double cruiseKn = compSpeeds.Length > 2
            ? Math.Clamp(compSpeeds[compSpeeds.Length / 2], takeoffKn, topKn)
            : 0.5 * (takeoffKn + topKn);

        double spanM = compiled?.MaxSpanM ?? request.MaxSpanM ?? 0.85;
        double areaM2 = compiled?.TargetAreaM2 ?? request.TargetAreaM2 ?? 0.085;
        double ar = areaM2 > 1e-6 ? (spanM * spanM) / areaM2 : 9.0;
        double taper = compiled?.EstimatedTaper ?? request.Taper ?? 0.30;
        double rootTcPct = compiled?.TargetRootThicknessPercent ?? request.TargetRootThicknessPercent ?? 10.5;
        double washoutDeg = compiled?.TargetWashoutDeg ?? request.TargetWashoutDeg ?? -0.6;

        var combinedFailures = new List<string>();
        if (failures is not null)
        {
            foreach (string f in failures)
                if (!string.IsNullOrWhiteSpace(f)) combinedFailures.Add(f.Trim());
        }
        if (compiled?.Warnings is { Count: > 0 })
        {
            foreach (var w in compiled.Warnings)
                if (!string.IsNullOrWhiteSpace(w.Message)) combinedFailures.Add(w.Message.Trim());
        }

        return new InfeasibleGrillInput(
            Discipline: string.IsNullOrWhiteSpace(request.Discipline) ? "wingfoil-surf" : request.Discipline.Trim(),
            RiderMassKg: riderKg,
            GearMassKg: gearKg,
            MaxSpanMm: Math.Round(spanM * 1000.0, 1),
            TargetAreaCm2: Math.Round(areaM2 * 10_000.0, 1),
            MinAspectRatio: Math.Round(Math.Max(5.5, ar * 0.88), 2),
            MaxAspectRatio: Math.Round(Math.Min(13.5, ar * 1.12), 2),
            TakeoffSpeedKnots: takeoffKn,
            CruiseSpeedKnots: cruiseKn,
            TopSpeedKnots: topKn,
            SubmergenceMeters: compiled?.DepthM ?? request.DepthM ?? 0.45,
            RootThicknessPercent: rootTcPct,
            TipTaperRatio: taper,
            WashoutDeg: washoutDeg,
            FailureSummaries: combinedFailures,
            PreferImperialDisplay: preferImperialDisplay,
            Water: request.Water ?? compiled?.Water);
    }

    public static InfeasibleGrillInput FromFoilReq2(
        FoilReq2Document document,
        IReadOnlyList<string>? failures = null,
        bool preferImperialDisplay = false)
    {
        ArgumentNullException.ThrowIfNull(document);
        var targets = RevisionGoalTargets.FromFoilReq2(document);
        double totalKg = (targets.RiderLoadNewtons ?? (87.5 * Gravity)) / Gravity;
        double riderKg = 80.0;
        double gearKg = 7.5;
        var doc1 = document.ToFoilReq1Document();
        var massField = doc1.Rider.Fields.FirstOrDefault(f => string.Equals(f.Key, "mass", StringComparison.OrdinalIgnoreCase));
        var foilMassField = doc1.Rider.Fields.FirstOrDefault(f =>
            string.Equals(f.Key, "foil_mass", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(f.Key, "kit", StringComparison.OrdinalIgnoreCase));
        if (massField is not null && massField.Quantity.TryToKg(out double mk))
            riderKg = mk;
        if (foilMassField is not null && foilMassField.Quantity.TryToKg(out double gk))
            gearKg = gk;
        else
            gearKg = Math.Max(0.0, totalKg - riderKg);

        double takeoffKn = targets.MaxTakeoffKnots ?? 10.5;
        double topKn = targets.MinVCritKnots ?? Math.Max(takeoffKn + 9.0, 20.0);
        double cruiseKn = Math.Round(0.5 * (takeoffKn + topKn), 1);

        return new InfeasibleGrillInput(
            Discipline: string.IsNullOrWhiteSpace(document.Brief.Discipline) ? "wingfoil-surf" : document.Brief.Discipline,
            RiderMassKg: riderKg,
            GearMassKg: gearKg,
            MaxSpanMm: targets.MaxSpanMm ?? 880.0,
            TargetAreaCm2: targets.TargetAreaCm2 ?? 750.0,
            MinAspectRatio: targets.MinAspectRatio ?? 8.5,
            MaxAspectRatio: targets.MaxAspectRatio ?? 11.0,
            TakeoffSpeedKnots: takeoffKn,
            CruiseSpeedKnots: cruiseKn,
            TopSpeedKnots: topKn,
            SubmergenceMeters: targets.SubmergenceMeters ?? 0.45,
            RootThicknessPercent: 10.5,
            TipTaperRatio: 0.28,
            WashoutDeg: -1.5,
            FailureSummaries: failures,
            PreferImperialDisplay: preferImperialDisplay,
            Water: document.Water.ToWaterRecord());
    }

    public static InfeasibleGrillPlan BuildPlan(InfeasibleGrillInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        double totalKg = Math.Max(35.0, input.RiderMassKg + input.GearMassKg);
        double totalLoadN = totalKg * Gravity;
        string forceDisplay = input.PreferImperialDisplay
            ? $"{Fmt(totalKg * PoundsPerKg, "0.#")} lb"
            : $"{Fmt(totalKg, "0.#")} kg";

        double areaCm2 = Math.Clamp(input.TargetAreaCm2 ?? 750.0, 350.0, 2600.0);
        double areaM2 = areaCm2 / 10_000.0;
        double spanMm = Math.Clamp(input.MaxSpanMm ?? 880.0, 450.0, 1600.0);
        double spanM = spanMm / 1000.0;
        double currentAr = (spanM * spanM) / areaM2;
        double minAr = input.MinAspectRatio ?? 8.0;
        double maxAr = input.MaxAspectRatio ?? 11.0;
        double takeoffKn = Math.Clamp(input.TakeoffSpeedKnots ?? 10.5, 5.0, 24.0);
        double topKn = Math.Clamp(input.TopSpeedKnots ?? Math.Max(takeoffKn + 8.0, 20.0), takeoffKn + 2.0, 42.0);
        double cruiseKn = Math.Clamp(input.CruiseSpeedKnots ?? 0.5 * (takeoffKn + topKn), takeoffKn, topKn);
        double depthM = Math.Clamp(input.SubmergenceMeters ?? 0.45, 0.10, 2.00);
        double rootTcPct = Math.Clamp(input.RootThicknessPercent ?? 10.5, 6.5, 16.0);
        double taper = Math.Clamp(input.TipTaperRatio ?? 0.28, 0.14, 0.65);
        double washoutDeg = Math.Clamp(input.WashoutDeg ?? -1.5, -5.0, 1.0);

        string joinedFailures = input.FailureSummaries is { Count: > 0 }
            ? string.Join(" | ", input.FailureSummaries)
            : "";

        // Calibrate pump-assisted wingfoil release speed (~10.4 kn effective board water speed in 10 kn wind, 18% hand-wing unweighting)
        // against modern HM/UHM benchmarks (650-700 cm² for 90 kg rider) so area suggestions stay compact instead of ballooning to 950-1,100 cm².
        double effectiveReleaseKn = Math.Max(takeoffKn, 10.4);
        double vTakeoffMps = effectiveReleaseKn * KnotsToMps;
        var water = input.Water ?? DisciplinePresets.DefaultSaltWater15C;
        double qTakeoff = 0.5 * water.Rho * vTakeoffMps * vTakeoffMps;
        double effectivePumpedLoadN = totalLoadN * PumpedLoadFactor;
        double requiredClTakeoff = effectivePumpedLoadN / Math.Max(1.0, qTakeoff * areaM2);

        var benchmarkPrior = WingfoilOutlineCatalog.ComputeBenchmarkSizingPrior(
            input.Discipline,
            input.RiderMassKg,
            input.GearMassKg,
            takeoffKn,
            0.5 * (minAr + maxAr), water: water);

        double physicsSuggestedCm2 = (effectivePumpedLoadN / Math.Max(1.0, qTakeoff * SafeTakeoffClCeiling)) * 10_000.0;
        double benchmarkFloorCm2 = Math.Max(benchmarkPrior.RecommendedAreaTargetCm2, 725.0);
        double rawSuggestedAreaCm2 = Math.Max(physicsSuggestedCm2, takeoffKn <= 11.2 && totalKg >= 85.0 ? benchmarkFloorCm2 : benchmarkPrior.RecommendedAreaTargetCm2);
        if (requiredClTakeoff > SafeTakeoffClCeiling)
            rawSuggestedAreaCm2 = Math.Max(rawSuggestedAreaCm2, areaCm2 + 45.0);
        double suggestedAreaCm2 = Math.Clamp(RoundToStep(rawSuggestedAreaCm2, 15.0), 450.0, 2400.0);

        double vTopMps = topKn * KnotsToMps;
        double qTop = 0.5 * water.Rho * vTopMps * vTopMps;
        double requiredClTop = totalLoadN / Math.Max(1.0, qTop * areaM2);
        double sigmaTop = (DisciplinePresets.StandardAtmospherePa + water.Rho * Gravity * depthM - water.Pv) / Math.Max(1.0, qTop);

        double meanChordM = areaM2 / Math.Max(0.2, spanM);
        double rootChordM = 2.0 * meanChordM / (1.0 + taper);
        double tipChordM = rootChordM * taper;
        double reTipTakeoff = (vTakeoffMps * tipChordM) / water.Nu;

        var questions = new List<InfeasibleGrillQuestion>();
        var bottlenecks = new List<string>();

        // Never match bare "lift" — high-speed cavitation and tip-unloading rationales frequently contain "low lift coeff" or "positive lift".
        bool lowEndPolarFailure = ContainsAny(joinedFailures, "takeoff", "stall", "cl_req", "low-end", "outside the section data", "angle beyond the section polar");
        bool takeoffConflict = requiredClTakeoff > SafeTakeoffClCeiling || (lowEndPolarFailure && areaCm2 < 880.0);
        bool areaBelowCompactPrior = areaCm2 + 15.0 <= suggestedAreaCm2;
        if ((takeoffConflict || areaBelowCompactPrior) && suggestedAreaCm2 >= areaCm2 + 15.0)
        {
            if (requiredClTakeoff > SafeTakeoffClCeiling || lowEndPolarFailure)
                bottlenecks.Add($"takeoff at {Fmt(takeoffKn, "0.#")} kn demands CL {Fmt(requiredClTakeoff, "0.00")} on {Fmt(areaCm2, "0")} cm² for {forceDisplay} total load");

            double midAreaCm2 = RoundToStep(0.5 * (areaCm2 + suggestedAreaCm2), 15.0);
            if (Math.Abs(midAreaCm2 - suggestedAreaCm2) < 10.0 || Math.Abs(midAreaCm2 - areaCm2) < 10.0)
                midAreaCm2 = Math.Round(0.5 * (areaCm2 + suggestedAreaCm2));

            double clSuggested = effectivePumpedLoadN / Math.Max(1.0, qTakeoff * (suggestedAreaCm2 / 10_000.0));
            bool suggestRaise = takeoffConflict || areaBelowCompactPrior;
            questions.Add(new InfeasibleGrillQuestion(
                QuestionId: "q-area-takeoff",
                Parameter: InfeasibleParameterKind.TargetAreaCm2,
                Title: "1. Front-wing area vs low-end takeoff load",
                CurrentValueText: $"{Fmt(areaCm2, "0")} cm²",
                UnitLabel: "cm²",
                WhyItConflicts: takeoffConflict
                    ? $"Supporting {forceDisplay} at {Fmt(takeoffKn, "0.#")} kn on {Fmt(areaCm2, "0")} cm² requires release CL {Fmt(requiredClTakeoff, "0.00")}, leaving tight low-end stall margin."
                    : $"Current {Fmt(areaCm2, "0")} cm² is below the {Fmt(suggestedAreaCm2, "0")} cm² reference target for {forceDisplay} at {Fmt(takeoffKn, "0.#")} kn.",
                TradeoffSummary: "Adding surface area lowers takeoff speed and eases low-Re polar convergence, at a modest top-speed drag cost.",
                Options:
                [
                    new InfeasibleGrillOption(
                        "area-suggested",
                        $"Raise target area to {Fmt(suggestedAreaCm2, "0")} cm²",
                        suggestedAreaCm2,
                        $"{Fmt(suggestedAreaCm2, "0")} cm²",
                        suggestRaise ? "Suggested" : null,
                        $"Brings pumped release CL to {Fmt(clSuggested, "0.00")} at {Fmt(takeoffKn, "0.#")} kn."),
                    new InfeasibleGrillOption(
                        "area-moderate",
                        $"Use intermediate area {Fmt(midAreaCm2, "0")} cm²",
                        midAreaCm2,
                        $"{Fmt(midAreaCm2, "0")} cm²",
                        null,
                        "Splits the difference between compact top-end speed and early lift."),
                    new InfeasibleGrillOption(
                        "area-keep",
                        $"Keep {Fmt(areaCm2, "0")} cm²",
                        areaCm2,
                        $"{Fmt(areaCm2, "0")} cm²",
                        suggestRaise ? "Keep current" : "Suggested",
                        "Preserves compact area; pair with section or speed adjustments below.")
                ],
                DefaultOptionId: suggestRaise ? "area-suggested" : "area-keep",
                MinCustomValue: 350.0,
                MaxCustomValue: 2400.0));
        }

        double effectiveAreaM2 = (questions.FirstOrDefault(q => q.Parameter == InfeasibleParameterKind.TargetAreaCm2) is { } aq &&
                                  aq.DefaultOptionId == "area-suggested"
            ? suggestedAreaCm2
            : areaCm2) / 10_000.0;
        double targetMidAr = Math.Clamp(0.5 * (minAr + maxAr), 6.0, 12.5);
        double suggestedSpanMm = RoundToStep(Math.Sqrt(effectiveAreaM2 * targetMidAr) * 1000.0, 10.0);
        bool arOutOfWindow = currentAr > maxAr + 0.05 || currentAr < minAr - 0.05;
        bool arConflict = arOutOfWindow || ContainsAny(joinedFailures, "aspect", "ar ", "deflection");
        if (arOutOfWindow)
        {
            bottlenecks.Add($"span {Fmt(spanMm, "0")} mm on {Fmt(areaCm2, "0")} cm² yields AR {Fmt(currentAr, "0.00")} outside [{Fmt(minAr, "0.#")}, {Fmt(maxAr, "0.#")}]");
        }

        {
            double highArTarget = Math.Clamp(maxAr - 0.2, minAr, 13.5);
            double highArSpanMm = RoundToStep(Math.Sqrt(effectiveAreaM2 * highArTarget) * 1000.0, 10.0);
            double compactSpanMm = RoundToStep(Math.Sqrt(effectiveAreaM2 * Math.Max(6.5, minAr)) * 1000.0, 10.0);
            bool suggestSpanChange = arOutOfWindow && Math.Abs(suggestedSpanMm - spanMm) >= 10.0;
            var spanOptions = new List<InfeasibleGrillOption>();
            if (Math.Abs(suggestedSpanMm - spanMm) >= 10.0)
            {
                spanOptions.Add(new InfeasibleGrillOption(
                    "span-suggested",
                    $"Set wingspan to {Fmt(suggestedSpanMm, "0")} mm (AR ~ {Fmt(targetMidAr, "0.#")})",
                    suggestedSpanMm,
                    $"{Fmt(suggestedSpanMm, "0")} mm",
                    suggestSpanChange ? "Suggested" : null,
                    "Places aspect ratio near the middle of the target glide and roll-agility band."));
            }
            if (Math.Abs(highArSpanMm - spanMm) >= 10.0 && Math.Abs(highArSpanMm - suggestedSpanMm) >= 10.0)
            {
                spanOptions.Add(new InfeasibleGrillOption(
                    "span-high-ar",
                    $"Higher-AR glide span {Fmt(highArSpanMm, "0")} mm (AR ~ {Fmt(highArTarget, "0.#")})",
                    highArSpanMm,
                    $"{Fmt(highArSpanMm, "0")} mm",
                    null,
                    "Raises glide efficiency near the upper aspect-ratio bound without exceeding it."));
            }
            if (Math.Abs(compactSpanMm - spanMm) >= 10.0 && Math.Abs(compactSpanMm - suggestedSpanMm) >= 10.0)
            {
                spanOptions.Add(new InfeasibleGrillOption(
                    "span-compact",
                    $"Compact wave span {Fmt(compactSpanMm, "0")} mm (AR ~ {Fmt(Math.Max(6.5, minAr), "0.#")})",
                    compactSpanMm,
                    $"{Fmt(compactSpanMm, "0")} mm",
                    null,
                    "Faster rail-to-rail roll response and wider tip Reynolds margin."));
            }
            spanOptions.Add(new InfeasibleGrillOption(
                "span-keep",
                $"Keep {Fmt(spanMm, "0")} mm (AR {Fmt(currentAr, "0.00")})",
                spanMm,
                $"{Fmt(spanMm, "0")} mm",
                suggestSpanChange ? "Keep current" : "Suggested",
                arOutOfWindow ? "Retains current wingspan ceiling." : $"Already inside AR {Fmt(minAr, "0.#")}–{Fmt(maxAr, "0.#")} window."));

            questions.Add(new InfeasibleGrillQuestion(
                QuestionId: "q-span-ar",
                Parameter: InfeasibleParameterKind.MaxSpanMm,
                Title: $"{questions.Count + 1}. Wingspan limit vs aspect-ratio window",
                CurrentValueText: $"{Fmt(spanMm, "0")} mm (AR {Fmt(currentAr, "0.00")})",
                UnitLabel: "mm",
                WhyItConflicts: arOutOfWindow
                    ? $"At {Fmt(areaCm2, "0")} cm², a {Fmt(spanMm, "0")} mm span sets AR = {Fmt(currentAr, "0.00")} outside target AR {Fmt(minAr, "0.#")}–{Fmt(maxAr, "0.#")}."
                    : $"Current {Fmt(spanMm, "0")} mm span on {Fmt(areaCm2, "0")} cm² gives AR = {Fmt(currentAr, "0.00")} inside target AR {Fmt(minAr, "0.#")}–{Fmt(maxAr, "0.#")}.",
                TradeoffSummary: "Span and area jointly set AR = span² / area; keeping your chosen span while raising AR requires trimming area proportionally.",
                Options: spanOptions,
                DefaultOptionId: suggestSpanChange ? "span-suggested" : "span-keep",
                MinCustomValue: 450.0,
                MaxCustomValue: 1500.0));
        }

        bool tipLiftFailure = ContainsAny(joinedFailures, "tip-lift", "outer-panel", "outer tip", "washout", "negative");
        bool lowReFailure = reTipTakeoff < MinSafeTipReynolds || ContainsAny(joinedFailures, "reynolds", "re_local", "taper");
        bool washoutNeedsChange = (tipLiftFailure || washoutDeg < -1.1) && Math.Abs((-0.6) - washoutDeg) >= 0.15;
        bool tipOrWashoutConflict = lowReFailure || washoutNeedsChange;
        if (tipOrWashoutConflict)
        {
            if (washoutNeedsChange)
                bottlenecks.Add($"at {Fmt(topKn, "0.#")} kn (wing CL {Fmt(requiredClTop, "0.00")}), washout {Fmt(washoutDeg, "0.#")}° unloads the outer panel");
            if (reTipTakeoff < MinSafeTipReynolds)
                bottlenecks.Add($"tip chord {Fmt(tipChordM * 1000.0, "0")} mm hits Re_tip {Fmt(reTipTakeoff, "0")} at {Fmt(takeoffKn, "0.#")} kn (below 58,000 laminar-bubble floor)");
        }

        if (reTipTakeoff < MinSafeTipReynolds || taper < 0.26)
        {
            double minTipChordM = (MinSafeTipReynolds * water.Nu) / Math.Max(1.0, vTakeoffMps);
            double suggestedTaper = Math.Clamp(Math.Round(Math.Max(0.28, minTipChordM / Math.Max(0.08, rootChordM)), 2), 0.26, 0.45);
            bool suggestTaperChange = suggestedTaper >= taper + 0.015;
            var taperOpts = new List<InfeasibleGrillOption>();
            if (suggestTaperChange)
            {
                taperOpts.Add(new InfeasibleGrillOption(
                    "taper-suggested",
                    $"Use {Fmt(suggestedTaper * 100.0, "0")} % tip taper ({Fmt(suggestedTaper, "0.00")})",
                    suggestedTaper,
                    Fmt(suggestedTaper, "0.00"),
                    "Suggested",
                    "Keeps tip Reynolds above the 58,000 floor across takeoff and cruise."));
            }
            if (Math.Abs(0.34 - taper) >= 0.02 && Math.Abs(0.34 - suggestedTaper) >= 0.02)
            {
                taperOpts.Add(new InfeasibleGrillOption(
                    "taper-elliptic",
                    "Moderate 34 % tip taper (0.34)",
                    0.34,
                    "0.34",
                    null,
                    "Extra stall forgiveness during carving turns and breach recovery."));
            }
            taperOpts.Add(new InfeasibleGrillOption(
                "taper-keep",
                $"Keep {Fmt(taper, "0.00")} taper",
                taper,
                Fmt(taper, "0.00"),
                suggestTaperChange ? "Keep current" : "Suggested",
                "Retains current tip chord ratio."));

            questions.Add(new InfeasibleGrillQuestion(
                QuestionId: "q-tip-taper",
                Parameter: InfeasibleParameterKind.TipTaperRatio,
                Title: $"{questions.Count + 1}. Tip chord taper ratio vs tip Reynolds floor",
                CurrentValueText: $"{Fmt(taper * 100.0, "0")} % of root ({Fmt(tipChordM * 1000.0, "0")} mm)",
                UnitLabel: "ratio",
                WhyItConflicts: $"A {Fmt(taper * 100.0, "0")} % tip chord ({Fmt(tipChordM * 1000.0, "0")} mm) drops local tip Reynolds to {Fmt(reTipTakeoff, "0")} at {Fmt(takeoffKn, "0.#")} kn, risking low-Re drag divergence or polar rejection.",
                TradeoffSummary: "Widening tip taper slightly keeps outer-panel boundary layers inside the attached polar bracket while retaining low tip vortex drag.",
                Options: taperOpts,
                DefaultOptionId: suggestTaperChange ? "taper-suggested" : "taper-keep",
                MinCustomValue: 0.18,
                MaxCustomValue: 0.60));
        }
        else if (washoutNeedsChange)
        {
            double suggestedWashout = requiredClTop < 0.28 ? -0.5 : -0.8;
            if (Math.Abs(suggestedWashout - washoutDeg) < 0.15)
                suggestedWashout = Math.Clamp(Math.Round(washoutDeg + 0.3, 1), -1.2, -0.3);
            bool hasDistinctWashout = Math.Abs(suggestedWashout - washoutDeg) >= 0.15;
            if (hasDistinctWashout)
            {
                questions.Add(new InfeasibleGrillQuestion(
                    QuestionId: "q-washout",
                    Parameter: InfeasibleParameterKind.WashoutDeg,
                    Title: $"{questions.Count + 1}. Tip washout vs high-speed tip unloading",
                    CurrentValueText: $"{Fmt(washoutDeg, "0.#")}°",
                    UnitLabel: "deg",
                    WhyItConflicts: $"At {Fmt(topKn, "0.#")} kn the wing only needs CL {Fmt(requiredClTop, "0.00")}; negative washout ({Fmt(washoutDeg, "0.#")}°) unloads the outer panel.",
                    TradeoffSummary: "Moderating geometric washout keeps outer panels positively loaded at top speed while preserving gentle tip-after-root stall.",
                    Options:
                    [
                        new InfeasibleGrillOption(
                            "washout-suggested",
                            $"Use gentler washout {Fmt(suggestedWashout, "0.#")}°",
                            suggestedWashout,
                            $"{Fmt(suggestedWashout, "0.#")}°",
                            "Suggested",
                            $"Maintains positive outer-panel lift and cleaner tip incidence up to {Fmt(topKn, "0.#")} kn."),
                        new InfeasibleGrillOption(
                            "washout-keep",
                            $"Keep {Fmt(washoutDeg, "0.#")}°",
                            washoutDeg,
                            $"{Fmt(washoutDeg, "0.#")}°",
                            "Keep current",
                            "Retains current twist distribution.")
                    ],
                    DefaultOptionId: "washout-suggested",
                    MinCustomValue: -4.5,
                    MaxCustomValue: 0.5));
            }
        }

        bool cavFailureMentioned = ContainsAny(joinedFailures, "cavitation", "sigma", "vcrit", "v_crit", "suction", "cp_min");
        bool cavOrTopSpeedConflict = sigmaTop < 2.45 || topKn >= 21.0 || cavFailureMentioned;
        if (cavFailureMentioned)
        {
            bottlenecks.Add($"high-speed suction peak crosses cavitation floor σ = {Fmt(sigmaTop, "0.00")} at {Fmt(topKn, "0.#")} kn");
        }

        // When cavitation governs (or to provide >= 3 concrete levers without falsely inflating wing area!), offer nose/section thickness relief.
        if ((cavOrTopSpeedConflict || questions.Count < 3) && rootTcPct < 12.3)
        {
            double suggestedTcPct = Math.Clamp(Math.Round(rootTcPct + 1.0, 1), 9.5, 12.6);
            if (suggestedTcPct >= rootTcPct + 0.3)
            {
                questions.Add(new InfeasibleGrillQuestion(
                    QuestionId: "q-root-tc-cav",
                    Parameter: InfeasibleParameterKind.RootThicknessPercent,
                    Title: $"{questions.Count + 1}. Section thickness & nose volume vs cavitation suction",
                    CurrentValueText: $"{Fmt(rootTcPct, "0.#")} % t/c",
                    UnitLabel: "%",
                    WhyItConflicts: cavFailureMentioned
                        ? $"At {Fmt(topKn, "0.#")} kn (CL {Fmt(requiredClTop, "0.00")}), thin or high-camber noses develop leading-edge suction spikes exceeding σ = {Fmt(sigmaTop, "0.00")}."
                        : $"A {Fmt(rootTcPct, "0.#")} % root section trades high-speed suction tolerance and carbon spar stiffness for slightly lower profile drag.",
                    TradeoffSummary: "Increasing section thickness slightly widens the low-suction incidence bucket against cavitation and boosts root bending stiffness.",
                    Options:
                    [
                        new InfeasibleGrillOption(
                            "tc-suggested",
                            $"Raise root thickness target to {Fmt(suggestedTcPct, "0.#")} %",
                            suggestedTcPct,
                            $"{Fmt(suggestedTcPct, "0.#")} %",
                            cavFailureMentioned ? "Suggested" : null,
                            "Widens leading-edge cavitation margin at high speed and increases carbon spar depth."),
                        new InfeasibleGrillOption(
                            "tc-keep",
                            $"Keep {Fmt(rootTcPct, "0.#")} % thickness",
                            rootTcPct,
                            $"{Fmt(rootTcPct, "0.#")} %",
                            cavFailureMentioned ? "Keep current" : "Suggested",
                            "Keeps thinner profile envelope.")
                    ],
                    DefaultOptionId: cavFailureMentioned ? "tc-suggested" : "tc-keep",
                    MinCustomValue: 7.0,
                    MaxCustomValue: 15.0));
            }
        }

        if (cavOrTopSpeedConflict)
        {
            double suggestedTopKn = Math.Max(takeoffKn + 4.5, RoundToStep(topKn - 1.5, 0.5));
            if (topKn > 21.5)
                suggestedTopKn = Math.Max(takeoffKn + 5.0, 20.0);
            bool canLowerTop = topKn - suggestedTopKn >= 0.5;
            if (canLowerTop)
            {
                questions.Add(new InfeasibleGrillQuestion(
                    QuestionId: "q-top-speed-cav",
                    Parameter: InfeasibleParameterKind.TopSpeedKnots,
                    Title: $"{questions.Count + 1}. Top-speed screening ceiling vs cavitation margin",
                    CurrentValueText: $"{Fmt(topKn, "0.#")} kn (σ = {Fmt(sigmaTop, "0.00")})",
                    UnitLabel: "kn",
                    WhyItConflicts: $"At {Fmt(topKn, "0.#")} kn and {Fmt(depthM, "0.##")} m submergence, cavitation number drops to σ = {Fmt(sigmaTop, "0.00")}, requiring very flat suction peaks.",
                    TradeoffSummary: "Lowering the steady 1g top-speed gate slightly avoids vetoing cambered wave-carving sections that accelerate quickly in surf.",
                    Options:
                    [
                        new InfeasibleGrillOption(
                            "top-suggested",
                            $"Target {Fmt(suggestedTopKn, "0.#")} kn steady top-speed gate",
                            suggestedTopKn,
                            $"{Fmt(suggestedTopKn, "0.#")} kn",
                            cavFailureMentioned ? "Suggested" : null,
                            "Widens cavitation headroom so wave-carving sections can clear high-speed screening."),
                        new InfeasibleGrillOption(
                            "top-keep",
                            $"Keep {Fmt(topKn, "0.#")} kn ceiling",
                            topKn,
                            $"{Fmt(topKn, "0.#")} kn",
                            cavFailureMentioned ? "Keep current" : "Suggested",
                            "Keeps strict high-speed cavitation screening active.")
                    ],
                    DefaultOptionId: cavFailureMentioned ? "top-suggested" : "top-keep",
                    MinCustomValue: takeoffKn + 2.0,
                    MaxCustomValue: 40.0));
            }
        }
        else if (takeoffConflict)
        {
            double suggestedTakeoffKn = RoundToStep(takeoffKn + 1.0, 0.5);
            questions.Add(new InfeasibleGrillQuestion(
                QuestionId: "q-takeoff-speed",
                Parameter: InfeasibleParameterKind.TakeoffSpeedKnots,
                Title: $"{questions.Count + 1}. Takeoff speed floor vs compact planform",
                CurrentValueText: $"{Fmt(takeoffKn, "0.#")} kn",
                UnitLabel: "kn",
                WhyItConflicts: $"A {Fmt(takeoffKn, "0.#")} kn takeoff floor concentrates high lift coefficient demand at the lowest Reynolds number in the sweep.",
                TradeoffSummary: "Allowing +1.0 kn takeoff speed cuts required takeoff CL by ~17 % if you prefer a smaller wing.",
                Options:
                [
                    new InfeasibleGrillOption(
                        "takeoff-keep",
                        $"Keep {Fmt(takeoffKn, "0.#")} kn takeoff floor",
                        takeoffKn,
                        $"{Fmt(takeoffKn, "0.#")} kn",
                        "Suggested",
                        "Works cleanly when paired with the suggested wing area above."),
                    new InfeasibleGrillOption(
                        "takeoff-relax",
                        $"Relax takeoff floor to {Fmt(suggestedTakeoffKn, "0.#")} kn",
                        suggestedTakeoffKn,
                        $"{Fmt(suggestedTakeoffKn, "0.#")} kn",
                        null,
                        "Lets a smaller, faster wing clear low-end stall checks.")
                ],
                DefaultOptionId: "takeoff-keep",
                MinCustomValue: 6.0,
                MaxCustomValue: Math.Max(7.0, topKn - 2.0)));
        }

        string headline = "Parameter walkthrough — resolve conflicting design gates";
        string diagnosis = bottlenecks.Count > 0
            ? "Why the candidate failed strict gates: " + string.Join("; ", bottlenecks) + ". Review the suggested adjustments below and re-run."
            : $"Review how wing area ({Fmt(areaCm2, "0")} cm²), span ({Fmt(spanMm, "0")} mm), tip geometry, and speed range ({Fmt(takeoffKn, "0.#")}–{Fmt(topKn, "0.#")} kn) trade off for {forceDisplay} total load.";

        var notes = new List<string>
        {
            $"Total rider + gear load evaluated: {forceDisplay} ({Fmt(totalLoadN, "0")} N) in {(input.Water is null ? "default " : "")}{(water.SalinityGPerKg > 0 ? "salt" : "fresh")} water at {Fmt(water.TemperatureC, "R")} °C, {Fmt(cruiseKn, "0.#")} kn cruise."
        };
        if (input.FailureSummaries is { Count: > 0 })
        {
            notes.Add($"Recorded gate findings ({input.FailureSummaries.Count}): {string.Join(" · ", input.FailureSummaries.Take(3))}");
        }

        return new InfeasibleGrillPlan(headline, diagnosis, questions, notes);
    }

    public static InfeasibleGrillAdjustment CompileAdjustment(
        InfeasibleGrillInput baseInput,
        IReadOnlyList<InfeasibleGrillChoice> choices) =>
        CompileAdjustment(baseInput, choices, customGoalsAndCriteriaText: null);

    public static InfeasibleGrillAdjustment CompileAdjustment(
        InfeasibleGrillInput baseInput,
        IReadOnlyList<InfeasibleGrillChoice> choices,
        string? customGoalsAndCriteriaText)
    {
        ArgumentNullException.ThrowIfNull(baseInput);
        ArgumentNullException.ThrowIfNull(choices);

        string discipline = string.IsNullOrWhiteSpace(baseInput.Discipline) ? "wingfoil-surf" : baseInput.Discipline.Trim();
        double riderKg = baseInput.RiderMassKg;
        double gearKg = baseInput.GearMassKg;
        double areaCm2 = baseInput.TargetAreaCm2 ?? 700.0;
        double spanMm = baseInput.MaxSpanMm ?? 850.0;
        double takeoffKn = baseInput.TakeoffSpeedKnots ?? 10.5;
        double topKn = baseInput.TopSpeedKnots ?? Math.Max(takeoffKn + 8.0, 22.0);
        double cruiseKn = baseInput.CruiseSpeedKnots ?? 0.5 * (takeoffKn + topKn);
        double depthM = baseInput.SubmergenceMeters ?? 0.45;
        double taper = baseInput.TipTaperRatio ?? 0.28;
        double washoutDeg = baseInput.WashoutDeg ?? -0.55;
        double rootTcPct = baseInput.RootThicknessPercent ?? 10.2;
        double minAr = baseInput.MinAspectRatio ?? 8.0;
        double maxAr = baseInput.MaxAspectRatio ?? 12.5;
        string? matchedOutlinePresetId = null;

        var diffs = new List<string>();
        var customNotes = new List<string>();

        foreach (var choice in choices)
        {
            if (!string.IsNullOrWhiteSpace(choice.CustomOverrideText))
                customNotes.Add(choice.CustomOverrideText.Trim());

            if (!double.IsFinite(choice.ChosenValue))
                continue;
            switch (choice.Parameter)
            {
                case InfeasibleParameterKind.TargetAreaCm2:
                    double nextArea = Math.Clamp(choice.ChosenValue, 350.0, 2600.0);
                    if (Math.Abs(nextArea - areaCm2) >= 1.0)
                        diffs.Add($"Area: {Fmt(areaCm2, "0")} cm² → {Fmt(nextArea, "0")} cm²");
                    areaCm2 = nextArea;
                    break;
                case InfeasibleParameterKind.MaxSpanMm:
                    double nextSpan = Math.Clamp(choice.ChosenValue, 450.0, 1600.0);
                    if (Math.Abs(nextSpan - spanMm) >= 1.0)
                        diffs.Add($"Span: {Fmt(spanMm, "0")} mm → {Fmt(nextSpan, "0")} mm");
                    spanMm = nextSpan;
                    break;
                case InfeasibleParameterKind.MaxAspectRatio:
                    double nextAr = Math.Clamp(choice.ChosenValue, 5.0, 16.0);
                    if (Math.Abs(nextAr - maxAr) >= 0.05)
                        diffs.Add($"Max AR: {Fmt(maxAr, "0.#")} → {Fmt(nextAr, "0.#")}");
                    maxAr = nextAr;
                    break;
                case InfeasibleParameterKind.TakeoffSpeedKnots:
                    double nextTakeoff = Math.Clamp(choice.ChosenValue, 5.0, 30.0);
                    if (Math.Abs(nextTakeoff - takeoffKn) >= 0.1)
                        diffs.Add($"Takeoff speed: {Fmt(takeoffKn, "0.#")} kn → {Fmt(nextTakeoff, "0.#")} kn");
                    takeoffKn = nextTakeoff;
                    break;
                case InfeasibleParameterKind.TopSpeedKnots:
                    double nextTop = Math.Clamp(choice.ChosenValue, takeoffKn + 1.5, Math.Max(45.0, takeoffKn + 1.5));
                    if (Math.Abs(nextTop - topKn) >= 0.1)
                        diffs.Add($"Top speed: {Fmt(topKn, "0.#")} kn → {Fmt(nextTop, "0.#")} kn");
                    topKn = nextTop;
                    break;
                case InfeasibleParameterKind.TipTaperRatio:
                    double nextTaper = Math.Clamp(choice.ChosenValue, 0.16, 0.65);
                    if (Math.Abs(nextTaper - taper) >= 0.01)
                        diffs.Add($"Tip taper: {Fmt(taper, "0.00")} → {Fmt(nextTaper, "0.00")}");
                    taper = nextTaper;
                    break;
                case InfeasibleParameterKind.WashoutDeg:
                    double nextWashout = Math.Clamp(choice.ChosenValue, -5.0, 1.0);
                    if (Math.Abs(nextWashout - washoutDeg) >= 0.05)
                        diffs.Add($"Washout: {Fmt(washoutDeg, "0.#")}° → {Fmt(nextWashout, "0.#")}°");
                    washoutDeg = nextWashout;
                    break;
                case InfeasibleParameterKind.RootThicknessPercent:
                    double nextTc = Math.Clamp(choice.ChosenValue, 6.5, 16.0);
                    if (Math.Abs(nextTc - rootTcPct) >= 0.1)
                        diffs.Add($"Root t/c: {Fmt(rootTcPct, "0.#")} % → {Fmt(nextTc, "0.#")} %");
                    rootTcPct = nextTc;
                    break;
                case InfeasibleParameterKind.SubmergenceMeters:
                    double nextDepth = Math.Clamp(choice.ChosenValue, 0.10, 2.00);
                    if (Math.Abs(nextDepth - depthM) >= 0.01)
                        diffs.Add($"Depth: {Fmt(depthM, "0.##")} m → {Fmt(nextDepth, "0.##")} m");
                    depthM = nextDepth;
                    break;
            }
        }

        if (!string.IsNullOrWhiteSpace(customGoalsAndCriteriaText))
            customNotes.Add(customGoalsAndCriteriaText.Trim());

        string? combinedCustomText = customNotes.Count > 0 ? string.Join("; ", customNotes) : null;
        if (!string.IsNullOrWhiteSpace(combinedCustomText))
        {
            // Fold free-text "Other…" goal and criterion changes through StudioBriefExtractor + outline preset matcher.
            var extracted = StudioBriefExtractor.ExtractFromPlainText(combinedCustomText);
            if (extracted.MatchedAnyField)
            {
                var targets = RevisionGoalTargets.FromFoilReq2(extracted.Document);
                if (!string.IsNullOrWhiteSpace(extracted.Document.Brief.Discipline) &&
                    extracted.SummaryParts.Any(s => s.Contains(extracted.Document.Brief.Discipline, StringComparison.OrdinalIgnoreCase)))
                {
                    discipline = extracted.Document.Brief.Discipline;
                    diffs.Add($"Discipline: {discipline}");
                }
                bool hasCustomArea = false;
                if (targets.TargetAreaCm2 is { } customArea && extracted.SummaryParts.Any(s => s.StartsWith("area ", StringComparison.OrdinalIgnoreCase)))
                {
                    hasCustomArea = true;
                    if (Math.Abs(customArea - areaCm2) >= 1.0)
                        diffs.Add($"Area (Other): {Fmt(areaCm2, "0")} cm² → {Fmt(customArea, "0")} cm²");
                    areaCm2 = Math.Clamp(customArea, 350.0, 2600.0);
                }

                bool hasCustomSpan = targets.MaxSpanMm is { } cSpan &&
                    extracted.SummaryParts.Any(s => s.StartsWith("span ", StringComparison.OrdinalIgnoreCase));
                bool hasCustomAr = targets.MaxAspectRatio is { } cAr &&
                    extracted.SummaryParts.Any(s => s.StartsWith("AR ", StringComparison.OrdinalIgnoreCase));

                if (hasCustomSpan && targets.MaxSpanMm is { } customSpan)
                {
                    if (Math.Abs(customSpan - spanMm) >= 1.0)
                        diffs.Add($"Span (Other): {Fmt(spanMm, "0")} mm → {Fmt(customSpan, "0")} mm");
                    spanMm = Math.Clamp(customSpan, 450.0, 1600.0);
                }

                if (hasCustomAr && targets.MaxAspectRatio is { } customAr)
                {
                    // A cap alone is planned a little under itself, so that rounding the area does not pass it.
                    double midCustomAr = targets.MinAspectRatio is { } loAr ? 0.5 * (loAr + customAr) : Math.Max(3.5, customAr - 0.4);
                    maxAr = Math.Max(maxAr, customAr);
                    minAr = Math.Min(minAr, targets.MinAspectRatio ?? midCustomAr);
                    if (!hasCustomSpan)
                    {
                        double derivedSpanMm = RoundToStep(Math.Sqrt((areaCm2 / 10_000.0) * midCustomAr) * 1000.0, 5.0);
                        diffs.Add($"AR / Span (Other): AR {Fmt(midCustomAr, "0.#")} → {Fmt(derivedSpanMm, "0")} mm");
                        spanMm = Math.Clamp(derivedSpanMm, 450.0, 1600.0);
                    }
                    else if (!hasCustomArea)
                    {
                        // Both Span (e.g. 950 mm) and AR (e.g. higher AR <= 11 -> ~10.6) were requested together without a fixed area:
                        // adjust Area = Span^2 / AR so both requested span and requested aspect ratio are honored without conflict!
                        double spanMetersForAr = spanMm / 1000.0;
                        double derivedAreaCm2 = Math.Clamp(RoundToStep((spanMetersForAr * spanMetersForAr / Math.Max(4.0, midCustomAr)) * 10_000.0, 10.0), 450.0, 2400.0);
                        if (Math.Abs(derivedAreaCm2 - areaCm2) >= 10.0)
                        {
                            diffs.Add($"Area (from {Fmt(spanMm, "0")} mm span @ AR {Fmt(midCustomAr, "0.#")}): {Fmt(areaCm2, "0")} cm² → {Fmt(derivedAreaCm2, "0")} cm²");
                            areaCm2 = derivedAreaCm2;
                        }
                    }
                }
                if (targets.MaxTakeoffKnots is { } customTo && extracted.SummaryParts.Any(s => s.Contains("takeoff", StringComparison.OrdinalIgnoreCase) || s.StartsWith("speed ", StringComparison.OrdinalIgnoreCase)))
                {
                    diffs.Add($"Takeoff speed (Other): {Fmt(takeoffKn, "0.#")} kn → {Fmt(customTo, "0.#")} kn");
                    takeoffKn = Math.Clamp(customTo, 5.0, 30.0);
                }
                if (targets.MinVCritKnots is { } customTop && extracted.SummaryParts.Any(s => s.Contains("cavitation", StringComparison.OrdinalIgnoreCase) || s.Contains("top", StringComparison.OrdinalIgnoreCase) || s.StartsWith("speed ", StringComparison.OrdinalIgnoreCase)))
                {
                    diffs.Add($"Top speed (Other): {Fmt(topKn, "0.#")} kn → {Fmt(customTop, "0.#")} kn");
                    topKn = Math.Clamp(customTop, takeoffKn + 1.5, Math.Max(45.0, takeoffKn + 1.5));
                }
                if (extracted.Document.Rider.Find("mass") is { Tag.Kind: "@stated", Quantity: { } mQty } && mQty.TryToKg(out double customKg) && Math.Abs(customKg - riderKg) >= 0.5)
                {
                    diffs.Add($"Rider mass (Other): {Fmt(riderKg, "0.#")} kg → {Fmt(customKg, "0.#")} kg");
                    riderKg = customKg;
                }
            }

            // Check if the designer named a planform outline preset or inspiration family in "Other…"
            var matchedPreset = WingfoilOutlineCatalog.MatchFromText(combinedCustomText);
            if (matchedPreset is not null &&
                (combinedCustomText.Contains("outline", StringComparison.OrdinalIgnoreCase) ||
                 combinedCustomText.Contains("solus", StringComparison.OrdinalIgnoreCase) ||
                 combinedCustomText.Contains("atlas", StringComparison.OrdinalIgnoreCase) ||
                 combinedCustomText.Contains("nomad", StringComparison.OrdinalIgnoreCase) ||
                 combinedCustomText.Contains("orca", StringComparison.OrdinalIgnoreCase) ||
                 combinedCustomText.Contains("sk8", StringComparison.OrdinalIgnoreCase) ||
                 combinedCustomText.Contains("eagle", StringComparison.OrdinalIgnoreCase) ||
                 combinedCustomText.Contains("art", StringComparison.OrdinalIgnoreCase) ||
                 combinedCustomText.Contains("fireball", StringComparison.OrdinalIgnoreCase) ||
                 combinedCustomText.Contains("spitfire", StringComparison.OrdinalIgnoreCase) ||
                 combinedCustomText.Contains("surge", StringComparison.OrdinalIgnoreCase) ||
                 combinedCustomText.Contains("moustache", StringComparison.OrdinalIgnoreCase) ||
                 combinedCustomText.Contains("reflex", StringComparison.OrdinalIgnoreCase) ||
                 combinedCustomText.Contains("straight-median", StringComparison.OrdinalIgnoreCase)))
            {
                matchedOutlinePresetId = matchedPreset.Id;
                taper = matchedPreset.TaperRatio;
                maxAr = Math.Max(maxAr, matchedPreset.AspectRatioMax);
                minAr = Math.Min(minAr, matchedPreset.AspectRatioMin);
                if (!combinedCustomText.Contains("span", StringComparison.OrdinalIgnoreCase))
                {
                    spanMm = RoundToStep(Math.Sqrt((areaCm2 / 10_000.0) * matchedPreset.ReferenceAspectRatio) * 1000.0, 5.0);
                }
                diffs.Add($"Outline (Other): {matchedPreset.DisplayName}");
            }

            diffs.Add($"Custom criteria: \"{combinedCustomText}\"");
        }

        if (topKn < takeoffKn + 2.0)   // the cruise lies at least 1 kn inside both
            topKn = takeoffKn + 4.0;
        cruiseKn = Math.Round(Math.Clamp(cruiseKn, takeoffKn + 1.0, topKn - 1.0), 1);

        double areaM2 = areaCm2 / 10_000.0;
        double spanM = spanMm / 1000.0;
        double resultingAr = (spanM * spanM) / Math.Max(1e-5, areaM2);

        double totalKg = Math.Max(35.0, riderKg + gearKg);
        double totalLoadN = totalKg * Gravity;
        double vTakeoffMps = takeoffKn * KnotsToMps;
        var water = baseInput.Water ?? DisciplinePresets.DefaultSaltWater15C;
        double qTakeoff = 0.5 * water.Rho * vTakeoffMps * vTakeoffMps;
        double clSteadyTakeoff = totalLoadN / Math.Max(1.0, qTakeoff * areaM2);
        double clPumpedTakeoff = (totalLoadN * PumpedLoadFactor) / Math.Max(1.0, qTakeoff * areaM2);

        double meanChordM = areaM2 / Math.Max(0.2, spanM);
        double rootChordM = 2.0 * meanChordM / (1.0 + taper);
        double tipChordM = rootChordM * taper;
        double reTip = (vTakeoffMps * tipChordM) / water.Nu;

        var remainingWarnings = new List<string>();
        if (clPumpedTakeoff > HardTakeoffClCeiling)
        {
            remainingWarnings.Add(
                $"Residual stall risk: {Fmt(areaCm2, "0")} cm² at {Fmt(takeoffKn, "0.#")} kn still requires pumped release CL {Fmt(clPumpedTakeoff, "0.00")} (steady 1g CL {Fmt(clSteadyTakeoff, "0.00")} > {Fmt(HardTakeoffClCeiling, "0.00")}). Raise area or takeoff speed further if the solver rejects low-end lift.");
        }
        if (baseInput.MinAspectRatio is { } baseMinAr && minAr <= baseMinAr && resultingAr < minAr - 0.15)
        {
            remainingWarnings.Add(
                $"Aspect ratio {Fmt(resultingAr, "0.00")} is below the {Fmt(minAr, "0.#")} floor; widen span or reduce area if high-AR glide is mandatory.");
        }
        if (resultingAr > maxAr + 0.15)
        {
            remainingWarnings.Add(
                $"Aspect ratio {Fmt(resultingAr, "0.00")} still exceeds {Fmt(maxAr, "0.#")}; shorten span or add area.");
        }
        if (reTip < 50_000.0)
        {
            remainingWarnings.Add(
                $"Tip Reynolds at takeoff is {Fmt(reTip, "0")} (< 50,000 polar bracket floor); increase tip taper or area.");
        }

        // Ensure compiled operating speeds represent actual on-foil flight speeds (pumped release >= 10.2 kn when area <= 800 cm²
        // unless explicitly testing a slower large pump wing) so 600-750 cm² wings evaluate at realistic apparent-wind speeds.
        double effectiveLowFlightKn = (areaCm2 <= 820.0 && takeoffKn < 10.2 && totalKg >= 75.0)
            ? 10.4
            : Math.Round(takeoffKn, 1);
        double effectiveCruiseKn = Math.Round(Math.Clamp(Math.Max(cruiseKn, effectiveLowFlightKn * 1.38), effectiveLowFlightKn + 1.5, topKn - 1.5), 1);

        var speeds = new List<double> { effectiveLowFlightKn, effectiveCruiseKn, Math.Round(topKn, 1) }
            .Distinct()
            .OrderBy(s => s)
            .ToArray();

        double baseWashout = baseInput.WashoutDeg ?? -0.6;
        double baseRootTc = baseInput.RootThicknessPercent ?? 10.5;
        double? changedWashout = Math.Abs(washoutDeg - baseWashout) >= 0.05 || baseInput.WashoutDeg.HasValue
            ? Math.Round(washoutDeg, 2)
            : null;
        double? changedRootTc = Math.Abs(rootTcPct - baseRootTc) >= 0.1 || (baseInput.RootThicknessPercent.HasValue && Math.Abs(rootTcPct - 10.5) >= 0.1)
            ? Math.Round(rootTcPct, 2)
            : null;

        var revisedReq = new WingBriefRequest(
            Discipline: discipline,
            LoadN: totalLoadN,
            MassKg: riderKg,
            KitKg: gearKg,
            SpeedsKn: speeds,
            DepthM: depthM,
            MaxSpanM: spanM,
            TargetAreaM2: areaM2,
            Taper: taper,
            TargetWashoutDeg: changedWashout,
            TargetRootThicknessPercent: changedRootTc,
            Water: baseInput.Water);

        var cmd = new StringBuilder();
        cmd.Append("/wing council");
        cmd.Append($" --discipline {revisedReq.Discipline}");
        cmd.Append($" --mass-kg {Fmt(riderKg, "0.#")}");
        cmd.Append($" --kit-kg {Fmt(gearKg, "0.#")}");
        cmd.Append($" --speeds-kn {string.Join(',', speeds.Select(s => Fmt(s, "0.#")))}");
        cmd.Append($" --max-span-m {Fmt(spanM, "0.###")}");
        cmd.Append($" --area-m2 {Fmt(areaM2, "0.####")}");
        cmd.Append($" --depth-m {Fmt(depthM, "0.##")}");
        cmd.Append($" --taper {Fmt(taper, "0.00")}");

        string summary = diffs.Count > 0
            ? $"Updated {diffs.Count} item(s) (AR {Fmt(resultingAr, "0.00")}, release CL {Fmt(clPumpedTakeoff, "0.00")}): {string.Join(" · ", diffs)}"
            : $"Re-running with current parameters (AR {Fmt(resultingAr, "0.00")}, release CL {Fmt(clPumpedTakeoff, "0.00")}).";

        return new InfeasibleGrillAdjustment(
            SummaryLine: summary,
            BeforeAfterLines: diffs.Count > 0 ? diffs : ["No parameter values changed from current baseline."],
            RevisedRequest: revisedReq,
            WingSlashCommand: cmd.ToString(),
            RemainingConflictWarnings: remainingWarnings,
            CustomGoalsAndCriteriaText: combinedCustomText,
            SelectedOutlinePresetId: matchedOutlinePresetId);
    }

    private static double RoundToStep(double value, double step) =>
        step > 0 ? Math.Round(value / step, MidpointRounding.AwayFromZero) * step : value;

    private static bool ContainsAny(string haystack, params string[] needles)
    {
        if (string.IsNullOrEmpty(haystack)) return false;
        foreach (string n in needles)
            if (haystack.Contains(n, StringComparison.OrdinalIgnoreCase))
                return true;
        return false;
    }

    private static string Fmt(double value, string format) =>
        value.ToString(format, CultureInfo.InvariantCulture);
}
