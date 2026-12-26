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
    SubmergenceMeters = 8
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

/// <summary>User-chosen numeric value for one <see cref="InfeasibleGrillQuestion"/>.</summary>
public sealed record InfeasibleGrillChoice(
    string QuestionId,
    InfeasibleParameterKind Parameter,
    double ChosenValue);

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
    bool PreferImperialDisplay = false);

/// <summary>Ordered parameter-tradeoff walkthrough generated deterministically from physics bottlenecks.</summary>
public sealed record InfeasibleGrillPlan(
    string Headline,
    string DiagnosisSummary,
    IReadOnlyList<InfeasibleGrillQuestion> Questions,
    IReadOnlyList<string> ResidualNotes);

/// <summary>Compiled revised brief, slash command, before/after diff lines, and any remaining conflict warnings.</summary>
public sealed record InfeasibleGrillAdjustment(
    string SummaryLine,
    IReadOnlyList<string> BeforeAfterLines,
    WingBriefRequest RevisedRequest,
    string WingSlashCommand,
    IReadOnlyList<string> RemainingConflictWarnings);

/// <summary>
/// Pure, deterministic, zero-I/O physics tradeoff advisor for infeasible or tight hydrofoil briefs (Wave 6 #3).
/// Computes exact takeoff lift capacity, aspect-ratio vs span/area geometric compatibility, high-speed outer-strip
/// washout/taper Reynolds margins, and cavitation-speed thickness tradeoffs.
/// Note: Method names intentionally avoid <c>Begin*</c>, <c>Update*</c>, and <c>Apply*</c> prefixes (ArchitectureTests IL guard).
/// </summary>
public static class InfeasibleParameterGriller
{
    private const double Gravity = 9.80665;
    private const double SaltRho = 1025.0;
    private const double SaltNu = 1.05e-6;
    private const double KnotsToMps = 0.5144444444444445;
    private const double PoundsPerKg = 2.2046226218487757;
    private const double SafeTakeoffClCeiling = 0.90;
    private const double HardTakeoffClCeiling = 1.02;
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

        var orderedSpeeds = request.SpeedsKn.Where(s => double.IsFinite(s) && s > 0).OrderBy(s => s).ToArray();
        double takeoffKn = orderedSpeeds.Length > 0 ? orderedSpeeds[0] : 10.0;
        double topKn = orderedSpeeds.Length > 1 ? orderedSpeeds[^1] : Math.Max(takeoffKn + 8.0, 20.0);
        double cruiseKn = orderedSpeeds.Length > 2
            ? orderedSpeeds[orderedSpeeds.Length / 2]
            : 0.5 * (takeoffKn + topKn);

        double spanM = compiled?.MaxSpanM ?? request.MaxSpanM ?? 0.85;
        double areaM2 = compiled?.TargetAreaM2 ?? request.TargetAreaM2 ?? 0.085;
        double ar = areaM2 > 1e-6 ? (spanM * spanM) / areaM2 : 9.0;
        double taper = compiled?.EstimatedTaper ?? request.Taper ?? 0.30;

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
            RootThicknessPercent: 10.5,
            TipTaperRatio: taper,
            WashoutDeg: -1.5,
            FailureSummaries: combinedFailures,
            PreferImperialDisplay: preferImperialDisplay);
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
            PreferImperialDisplay: preferImperialDisplay);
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

        double vTakeoffMps = takeoffKn * KnotsToMps;
        double qTakeoff = 0.5 * SaltRho * vTakeoffMps * vTakeoffMps;
        double requiredClTakeoff = totalLoadN / Math.Max(1.0, qTakeoff * areaM2);
        double suggestedAreaCm2 = RoundToStep((totalLoadN / Math.Max(1.0, qTakeoff * SafeTakeoffClCeiling)) * 10_000.0, 25.0);
        suggestedAreaCm2 = Math.Clamp(Math.Max(suggestedAreaCm2, areaCm2), 450.0, 2400.0);

        double vTopMps = topKn * KnotsToMps;
        double qTop = 0.5 * SaltRho * vTopMps * vTopMps;
        double requiredClTop = totalLoadN / Math.Max(1.0, qTop * areaM2);
        double sigmaTop = (101_325.0 + SaltRho * Gravity * depthM - 2_338.0) / Math.Max(1.0, qTop);

        double meanChordM = areaM2 / Math.Max(0.2, spanM);
        double rootChordM = 2.0 * meanChordM / (1.0 + taper);
        double tipChordM = rootChordM * taper;
        double reTipTakeoff = (vTakeoffMps * tipChordM) / SaltNu;

        var questions = new List<InfeasibleGrillQuestion>();
        var bottlenecks = new List<string>();

        bool takeoffConflict = requiredClTakeoff > SafeTakeoffClCeiling ||
            ContainsAny(joinedFailures, "takeoff", "stall", "cl_req", "lift");
        if (takeoffConflict || areaCm2 < 850.0)
        {
            if (requiredClTakeoff > SafeTakeoffClCeiling)
                bottlenecks.Add($"takeoff at {Fmt(takeoffKn, "0.#")} kn demands CL {Fmt(requiredClTakeoff, "0.00")} on {Fmt(areaCm2, "0")} cm² for {forceDisplay} total load");

            double midAreaCm2 = RoundToStep(0.5 * (areaCm2 + suggestedAreaCm2), 25.0);
            if (Math.Abs(midAreaCm2 - suggestedAreaCm2) < 10.0)
                midAreaCm2 = Math.Max(450.0, suggestedAreaCm2 - 50.0);

            double clSuggested = totalLoadN / Math.Max(1.0, qTakeoff * (suggestedAreaCm2 / 10_000.0));
            questions.Add(new InfeasibleGrillQuestion(
                QuestionId: "q-area-takeoff",
                Parameter: InfeasibleParameterKind.TargetAreaCm2,
                Title: "1. Front-wing area vs low-end takeoff load",
                CurrentValueText: $"{Fmt(areaCm2, "0")} cm²",
                UnitLabel: "cm²",
                WhyItConflicts: $"Supporting {forceDisplay} at {Fmt(takeoffKn, "0.#")} kn on {Fmt(areaCm2, "0")} cm² requires wing CL {Fmt(requiredClTakeoff, "0.00")}, leaving little or no stall margin.",
                TradeoffSummary: "Adding surface area lowers takeoff speed and eases low-Re polar convergence, at a modest top-speed drag cost.",
                Options:
                [
                    new InfeasibleGrillOption(
                        "area-suggested",
                        $"Raise target area to {Fmt(suggestedAreaCm2, "0")} cm²",
                        suggestedAreaCm2,
                        $"{Fmt(suggestedAreaCm2, "0")} cm²",
                        "Suggested",
                        $"Brings required takeoff CL down to {Fmt(clSuggested, "0.00")} at {Fmt(takeoffKn, "0.#")} kn."),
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
                        "Keep current",
                        "Preserves compact area; pair with a higher takeoff speed floor below if needed.")
                ],
                DefaultOptionId: requiredClTakeoff > SafeTakeoffClCeiling ? "area-suggested" : "area-keep",
                MinCustomValue: 350.0,
                MaxCustomValue: 2400.0));
        }

        double effectiveAreaM2 = (questions.FirstOrDefault(q => q.Parameter == InfeasibleParameterKind.TargetAreaCm2) is { } aq &&
                                  aq.DefaultOptionId == "area-suggested"
            ? suggestedAreaCm2
            : areaCm2) / 10_000.0;
        double targetMidAr = Math.Clamp(0.5 * (minAr + maxAr), 6.0, 12.5);
        double suggestedSpanMm = RoundToStep(Math.Sqrt(effectiveAreaM2 * targetMidAr) * 1000.0, 10.0);
        bool arConflict = currentAr > maxAr + 0.05 || currentAr < minAr - 0.05 ||
            ContainsAny(joinedFailures, "aspect", "span", "ar ", "deflection");
        if (arConflict)
        {
            bottlenecks.Add($"span {Fmt(spanMm, "0")} mm on {Fmt(areaCm2, "0")} cm² yields AR {Fmt(currentAr, "0.00")} outside [{Fmt(minAr, "0.#")}, {Fmt(maxAr, "0.#")}]");
        }

        {
            double compactSpanMm = RoundToStep(Math.Sqrt(effectiveAreaM2 * Math.Max(6.5, minAr)) * 1000.0, 10.0);
            questions.Add(new InfeasibleGrillQuestion(
                QuestionId: "q-span-ar",
                Parameter: InfeasibleParameterKind.MaxSpanMm,
                Title: $"{questions.Count + 1}. Wingspan limit vs aspect-ratio window",
                CurrentValueText: $"{Fmt(spanMm, "0")} mm (AR {Fmt(currentAr, "0.00")})",
                UnitLabel: "mm",
                WhyItConflicts: $"At {Fmt(areaCm2, "0")} cm², a {Fmt(spanMm, "0")} mm span sets AR = {Fmt(currentAr, "0.00")} while the brief targets AR {Fmt(minAr, "0.#")}–{Fmt(maxAr, "0.#")}.",
                TradeoffSummary: "Matching span to the middle of the AR window keeps tip chords wide enough for clean attached flow and limits tip bending deflection.",
                Options:
                [
                    new InfeasibleGrillOption(
                        "span-suggested",
                        $"Set wingspan to {Fmt(suggestedSpanMm, "0")} mm (AR ~ {Fmt(targetMidAr, "0.#")})",
                        suggestedSpanMm,
                        $"{Fmt(suggestedSpanMm, "0")} mm",
                        "Suggested",
                        "Places aspect ratio squarely inside the target glide and roll-agility band."),
                    new InfeasibleGrillOption(
                        "span-compact",
                        $"Compact wave span {Fmt(compactSpanMm, "0")} mm (AR ~ {Fmt(Math.Max(6.5, minAr), "0.#")})",
                        compactSpanMm,
                        $"{Fmt(compactSpanMm, "0")} mm",
                        null,
                        "Faster rail-to-rail roll response and wider tip Reynolds margin."),
                    new InfeasibleGrillOption(
                        "span-keep",
                        $"Keep {Fmt(spanMm, "0")} mm",
                        spanMm,
                        $"{Fmt(spanMm, "0")} mm",
                        "Keep current",
                        "Retains original wingspan ceiling.")
                ],
                DefaultOptionId: arConflict ? "span-suggested" : "span-keep",
                MinCustomValue: 450.0,
                MaxCustomValue: 1500.0));
        }

        bool tipOrWashoutConflict = requiredClTop < 0.28 || washoutDeg < -1.8 || reTipTakeoff < MinSafeTipReynolds ||
            ContainsAny(joinedFailures, "tip-lift", "outer", "washout", "negative", "reynolds", "re_local", "taper");
        if (tipOrWashoutConflict)
        {
            if (ContainsAny(joinedFailures, "tip-lift", "outer", "washout") || washoutDeg < -1.8)
                bottlenecks.Add($"at {Fmt(topKn, "0.#")} kn (wing CL {Fmt(requiredClTop, "0.00")}), washout {Fmt(washoutDeg, "0.#")}° drives outer-panel lift negative");
            if (reTipTakeoff < MinSafeTipReynolds)
                bottlenecks.Add($"tip chord {Fmt(tipChordM * 1000.0, "0")} mm hits Re_tip {Fmt(reTipTakeoff, "0")} at {Fmt(takeoffKn, "0.#")} kn (below 58,000 laminar-bubble floor)");
        }

        if (reTipTakeoff < MinSafeTipReynolds || taper < 0.26)
        {
            double minTipChordM = (MinSafeTipReynolds * SaltNu) / Math.Max(1.0, vTakeoffMps);
            double suggestedTaper = Math.Clamp(Math.Round(Math.Max(0.28, minTipChordM / Math.Max(0.08, rootChordM)), 2), 0.26, 0.45);
            questions.Add(new InfeasibleGrillQuestion(
                QuestionId: "q-tip-taper",
                Parameter: InfeasibleParameterKind.TipTaperRatio,
                Title: $"{questions.Count + 1}. Tip chord taper ratio vs tip Reynolds floor",
                CurrentValueText: $"{Fmt(taper * 100.0, "0")} % of root ({Fmt(tipChordM * 1000.0, "0")} mm)",
                UnitLabel: "ratio",
                WhyItConflicts: $"A {Fmt(taper * 100.0, "0")} % tip chord ({Fmt(tipChordM * 1000.0, "0")} mm) drops local tip Reynolds to {Fmt(reTipTakeoff, "0")} at {Fmt(takeoffKn, "0.#")} kn, triggering low-Re drag divergence or polar rejection.",
                TradeoffSummary: "Widening tip taper slightly keeps outer-panel boundary layers inside the attached polar bracket while retaining low tip vortex drag.",
                Options:
                [
                    new InfeasibleGrillOption(
                        "taper-suggested",
                        $"Use {Fmt(suggestedTaper * 100.0, "0")} % tip taper ({Fmt(suggestedTaper, "0.00")})",
                        suggestedTaper,
                        Fmt(suggestedTaper, "0.00"),
                        "Suggested",
                        "Keeps tip Reynolds above the 58,000 floor across takeoff and cruise."),
                    new InfeasibleGrillOption(
                        "taper-elliptic",
                        "Moderate 34 % tip taper (0.34)",
                        0.34,
                        "0.34",
                        null,
                        "Extra stall forgiveness during carving turns and breach recovery."),
                    new InfeasibleGrillOption(
                        "taper-keep",
                        $"Keep {Fmt(taper, "0.00")} taper",
                        taper,
                        Fmt(taper, "0.00"),
                        "Keep current",
                        "Retains narrow tip chord.")
                ],
                DefaultOptionId: "taper-suggested",
                MinCustomValue: 0.18,
                MaxCustomValue: 0.60));
        }
        else
        {
            double suggestedWashout = requiredClTop < 0.28 ? -0.8 : -1.2;
            questions.Add(new InfeasibleGrillQuestion(
                QuestionId: "q-washout",
                Parameter: InfeasibleParameterKind.WashoutDeg,
                Title: $"{questions.Count + 1}. Tip washout vs high-speed tip unloading",
                CurrentValueText: $"{Fmt(washoutDeg, "0.#")}°",
                UnitLabel: "deg",
                WhyItConflicts: $"At {Fmt(topKn, "0.#")} kn the wing only needs CL {Fmt(requiredClTop, "0.00")}; strong negative washout ({Fmt(washoutDeg, "0.#")}°) unloads the tips past zero lift.",
                TradeoffSummary: "Moderating geometric washout keeps outer panels positively loaded at top speed while preserving gentle tip-after-root stall.",
                Options:
                [
                    new InfeasibleGrillOption(
                        "washout-suggested",
                        $"Use gentler washout {Fmt(suggestedWashout, "0.#")}°",
                        suggestedWashout,
                        $"{Fmt(suggestedWashout, "0.#")}°",
                        "Suggested",
                        $"Maintains positive outer-panel lift up to {Fmt(topKn, "0.#")} kn."),
                    new InfeasibleGrillOption(
                        "washout-neutral",
                        "Near-neutral −0.4° washout",
                        -0.4,
                        "-0.4°",
                        null,
                        "Maximizes high-speed span efficiency for flat-water speed runs."),
                    new InfeasibleGrillOption(
                        "washout-keep",
                        $"Keep {Fmt(washoutDeg, "0.#")}°",
                        washoutDeg,
                        $"{Fmt(washoutDeg, "0.#")}°",
                        "Keep current",
                        "Retains current twist distribution.")
                ],
                DefaultOptionId: tipOrWashoutConflict ? "washout-suggested" : "washout-keep",
                MinCustomValue: -4.5,
                MaxCustomValue: 0.5));
        }

        bool cavOrTopSpeedConflict = sigmaTop < 1.25 || topKn >= 22.0 ||
            ContainsAny(joinedFailures, "cavitation", "sigma", "vcrit", "v_crit", "suction", "cp_min");
        if (cavOrTopSpeedConflict)
        {
            double suggestedTopKn = Math.Max(takeoffKn + 5.0, RoundToStep(Math.Min(topKn, 21.0), 0.5));
            if (Math.Abs(suggestedTopKn - topKn) < 0.4)
                suggestedTopKn = Math.Max(takeoffKn + 4.0, topKn - 1.5);
            questions.Add(new InfeasibleGrillQuestion(
                QuestionId: "q-top-speed-cav",
                Parameter: InfeasibleParameterKind.TopSpeedKnots,
                Title: $"{questions.Count + 1}. Top-speed ceiling vs cavitation margin",
                CurrentValueText: $"{Fmt(topKn, "0.#")} kn (σ = {Fmt(sigmaTop, "0.00")})",
                UnitLabel: "kn",
                WhyItConflicts: $"At {Fmt(topKn, "0.#")} kn and {Fmt(depthM, "0.##")} m submergence, cavitation number drops to σ = {Fmt(sigmaTop, "0.00")}, requiring very flat suction peaks.",
                TradeoffSummary: "Trimming the top-speed gate slightly (or pairing with a thinner low-suction section) avoids rejecting high-lift surf sections.",
                Options:
                [
                    new InfeasibleGrillOption(
                        "top-suggested",
                        $"Target {Fmt(suggestedTopKn, "0.#")} kn top-speed gate",
                        suggestedTopKn,
                        $"{Fmt(suggestedTopKn, "0.#")} kn",
                        "Suggested",
                        "Widens cavitation headroom so cambered carving sections can pass."),
                    new InfeasibleGrillOption(
                        "top-keep",
                        $"Keep {Fmt(topKn, "0.#")} kn ceiling",
                        topKn,
                        $"{Fmt(topKn, "0.#")} kn",
                        "Keep current",
                        "Keeps strict high-speed cavitation screening active.")
                ],
                DefaultOptionId: ContainsAny(joinedFailures, "cavitation", "sigma", "vcrit", "v_crit") ? "top-suggested" : "top-keep",
                MinCustomValue: takeoffKn + 2.0,
                MaxCustomValue: 40.0));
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
            $"Total rider + gear load evaluated: {forceDisplay} ({Fmt(totalLoadN, "0")} N) in salt water at {Fmt(cruiseKn, "0.#")} kn cruise."
        };
        if (input.FailureSummaries is { Count: > 0 })
        {
            notes.Add($"Recorded gate findings ({input.FailureSummaries.Count}): {string.Join(" · ", input.FailureSummaries.Take(3))}");
        }

        return new InfeasibleGrillPlan(headline, diagnosis, questions, notes);
    }

    public static InfeasibleGrillAdjustment CompileAdjustment(
        InfeasibleGrillInput baseInput,
        IReadOnlyList<InfeasibleGrillChoice> choices)
    {
        ArgumentNullException.ThrowIfNull(baseInput);
        ArgumentNullException.ThrowIfNull(choices);

        double areaCm2 = baseInput.TargetAreaCm2 ?? 750.0;
        double spanMm = baseInput.MaxSpanMm ?? 880.0;
        double takeoffKn = baseInput.TakeoffSpeedKnots ?? 10.5;
        double topKn = baseInput.TopSpeedKnots ?? Math.Max(takeoffKn + 8.0, 20.0);
        double cruiseKn = baseInput.CruiseSpeedKnots ?? 0.5 * (takeoffKn + topKn);
        double depthM = baseInput.SubmergenceMeters ?? 0.45;
        double taper = baseInput.TipTaperRatio ?? 0.28;
        double washoutDeg = baseInput.WashoutDeg ?? -1.5;
        double rootTcPct = baseInput.RootThicknessPercent ?? 10.5;
        double maxAr = baseInput.MaxAspectRatio ?? 11.0;

        var diffs = new List<string>();

        foreach (var choice in choices)
        {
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
                    double nextAr = Math.Clamp(choice.ChosenValue, 5.0, 15.0);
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
                    double nextTop = Math.Clamp(choice.ChosenValue, takeoffKn + 1.5, 45.0);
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

        if (topKn <= takeoffKn + 1.0)
            topKn = takeoffKn + 4.0;
        cruiseKn = Math.Round(Math.Clamp(cruiseKn, takeoffKn + 1.0, topKn - 1.0), 1);

        double areaM2 = areaCm2 / 10_000.0;
        double spanM = spanMm / 1000.0;
        double resultingAr = (spanM * spanM) / Math.Max(1e-5, areaM2);

        double totalKg = Math.Max(35.0, baseInput.RiderMassKg + baseInput.GearMassKg);
        double totalLoadN = totalKg * Gravity;
        double vTakeoffMps = takeoffKn * KnotsToMps;
        double qTakeoff = 0.5 * SaltRho * vTakeoffMps * vTakeoffMps;
        double clTakeoff = totalLoadN / Math.Max(1.0, qTakeoff * areaM2);

        double meanChordM = areaM2 / Math.Max(0.2, spanM);
        double rootChordM = 2.0 * meanChordM / (1.0 + taper);
        double tipChordM = rootChordM * taper;
        double reTip = (vTakeoffMps * tipChordM) / SaltNu;

        var remainingWarnings = new List<string>();
        if (clTakeoff > HardTakeoffClCeiling)
        {
            remainingWarnings.Add(
                $"Residual stall risk: {Fmt(areaCm2, "0")} cm² at {Fmt(takeoffKn, "0.#")} kn still requires CL {Fmt(clTakeoff, "0.00")} (> 1.02). Raise area or takeoff speed further if the solver rejects low-end lift.");
        }
        if (baseInput.MinAspectRatio is { } minAr && resultingAr < minAr - 0.15)
        {
            remainingWarnings.Add(
                $"Aspect ratio {Fmt(resultingAr, "0.00")} is below the original {Fmt(minAr, "0.#")} floor; widen span or reduce area if high-AR glide is mandatory.");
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

        var speeds = new List<double> { Math.Round(takeoffKn, 1), cruiseKn, Math.Round(topKn, 1) }
            .Distinct()
            .OrderBy(s => s)
            .ToArray();

        var revisedReq = new WingBriefRequest(
            Discipline: string.IsNullOrWhiteSpace(baseInput.Discipline) ? "wingfoil-surf" : baseInput.Discipline,
            LoadN: totalLoadN,
            MassKg: baseInput.RiderMassKg,
            KitKg: baseInput.GearMassKg,
            SpeedsKn: speeds,
            DepthM: depthM,
            MaxSpanM: spanM,
            TargetAreaM2: areaM2,
            Taper: taper);

        var cmd = new StringBuilder();
        cmd.Append("/wing council");
        cmd.Append($" --discipline {revisedReq.Discipline}");
        cmd.Append($" --mass-kg {Fmt(baseInput.RiderMassKg, "0.#")}");
        cmd.Append($" --kit-kg {Fmt(baseInput.GearMassKg, "0.#")}");
        cmd.Append($" --speeds-kn {string.Join(',', speeds.Select(s => Fmt(s, "0.#")))}");
        cmd.Append($" --max-span-m {Fmt(spanM, "0.###")}");
        cmd.Append($" --area-m2 {Fmt(areaM2, "0.####")}");
        cmd.Append($" --depth-m {Fmt(depthM, "0.##")}");
        cmd.Append($" --taper {Fmt(taper, "0.00")}");

        string summary = diffs.Count > 0
            ? $"Updated {diffs.Count} parameter(s) (AR {Fmt(resultingAr, "0.00")}, takeoff CL {Fmt(clTakeoff, "0.00")}): {string.Join(" · ", diffs)}"
            : $"Re-running with current parameters (AR {Fmt(resultingAr, "0.00")}, takeoff CL {Fmt(clTakeoff, "0.00")}).";

        return new InfeasibleGrillAdjustment(
            SummaryLine: summary,
            BeforeAfterLines: diffs.Count > 0 ? diffs : ["No parameter values changed from current baseline."],
            RevisedRequest: revisedReq,
            WingSlashCommand: cmd.ToString(),
            RemainingConflictWarnings: remainingWarnings);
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
