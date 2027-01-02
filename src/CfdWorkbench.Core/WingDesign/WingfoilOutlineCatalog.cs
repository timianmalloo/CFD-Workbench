using System.Globalization;
using System.Text.RegularExpressions;

namespace CfdWorkbench.Core.WingDesign;

/// <summary>
/// Clean-room parametric planform outline preset inspired by modern 2025-2026 HM/UHM carbon wingfoil geometry families
/// (strictly macro planform/arch/AR/taper topology paired with <c>Gen</c> catalog profiles under <c>COMMIT-02</c>;
/// zero proprietary airfoil coordinates). All user-facing text passes <c>LAB-01</c> and <c>FR-020</c>.
/// </summary>
public sealed record WingfoilOutlinePreset(
    string Id,
    string DisplayName,
    string Discipline,
    string InspirationFamily,
    string Description,
    PlanformOutline Outline,
    ArchFamily Arch,
    double AspectRatioMin,
    double AspectRatioMax,
    double ReferenceAspectRatio,
    double ReferenceAreaCm2At90Kg,
    double ReferenceSpanMmAt90Kg,
    double TaperRatio,
    double SweepQuarterChordDeg,
    double ArchAngleDeg,
    double WashoutDeg,
    string RootProfileId,
    string MidProfileId,
    string TipProfileId,
    double RootThicknessRatio,
    double MidThicknessRatio,
    double TipThicknessRatio,
    IReadOnlyList<string> CitedRuleIds);

/// <summary>
/// Calibrated rider-mass and wind/takeoff-speed sizing prior reflecting pump-assisted hand-wing release (~18% hand-wing
/// vertical unweighting + dynamic heave lift) and apparent-wind on-foil cruise (1.35-1.85x true wind speed).
/// </summary>
public sealed record WingfoilBenchmarkSizingPrior(
    double RecommendedAreaMinCm2,
    double RecommendedAreaTargetCm2,
    double RecommendedAreaMaxCm2,
    double RecommendedSpanMm,
    double RecommendedAspectRatio,
    double EstimatedPumpReleaseWaterSpeedKn,
    double EstimatedSteady1GMinSpeedKn,
    double EstimatedApparentWindCruiseKn,
    double EffectivePumpedReleaseCl,
    double SteadyCruiseCl,
    string MatchedPresetId);

/// <summary>
/// Pure, zero-I/O inventory of modern wingfoil planform outlines and calibrated pump-release/apparent-wind sizing priors.
/// Note: Method names avoid <c>Begin*</c>, <c>Update*</c>, and <c>Apply*</c> prefixes (<c>ArchitectureTests</c>).
/// </summary>
public static class WingfoilOutlineCatalog
{
    private const double Gravity = 9.80665;
    private const double KnotsToMps = 0.5144444444444445;

    /// <summary>Hand-wing upward force share during pumped wingfoil takeoff (~18% unweighting).</summary>
    public const double PumpedHandWingLoadFactor = 0.82;

    /// <summary>Achievable transient 3D wing lift coefficient during dynamic pump-heave release on modern high-camber/UHM foils.</summary>
    public const double MaxPumpedReleaseCl = 1.28;

    /// <summary>Comfortable steady 1g low-end lulls/jibe wing lift coefficient once pre-stall alpha (&gt; 6 deg) is admitted.</summary>
    public const double SteadyLowEndClCeiling = 1.12;

    public static IReadOnlyList<WingfoilOutlinePreset> All { get; } =
    [
        new(
            Id: "reflex-glider-ar14",
            DisplayName: "Ultra-High-AR Reflex Glider (AR 14)",
            Discipline: "downwind",
            InspirationFamily: "Ultra-high-AR reflex-center to cambered-tip UHM glider class",
            Description: "Constant high-aspect slender planform pairing a low-moment root/mid section with higher-camber thin tips and minimal -0.3 deg washout for light-wind glide.",
            Outline: PlanformOutline.ReflexHighAspect,
            Arch: ArchFamily.Anhedral,
            AspectRatioMin: 12.4,
            AspectRatioMax: 14.4,
            ReferenceAspectRatio: 14.0,
            ReferenceAreaCm2At90Kg: 650.0,
            ReferenceSpanMmAt90Kg: 955.0,
            TaperRatio: 0.28,
            SweepQuarterChordDeg: 1.5,
            ArchAngleDeg: -2.2,
            WashoutDeg: -0.30,
            RootProfileId: "cfdw-glide-root-115",
            MidProfileId: "cfdw-speed-082",
            TipProfileId: "cfdw-dw-092",
            RootThicknessRatio: 0.100,
            MidThicknessRatio: 0.085,
            TipThicknessRatio: 0.082,
            CitedRuleIds: ["K3D-SEC-01", "K3D-SEC-08", "K3D-PLAN-01", "K3D-TWIST-02", "K3D-MFG-01"]),

        new(
            Id: "high-camber-glider-ar106",
            DisplayName: "High-Camber Low-Sweep Glider (AR 10.6)",
            Discipline: "wingfoil-freeride",
            InspirationFamily: "Rear-balanced high-camber low-sweep freeride/swell class",
            Description: "Low-sweep fuller mid-chord glider delivering early pump release on compact 650-720 cm² areas while holding clean positive tip lift past 24 kn.",
            Outline: PlanformOutline.LowSweepHighCamber,
            Arch: ArchFamily.Gull,
            AspectRatioMin: 9.8,
            AspectRatioMax: 11.4,
            ReferenceAspectRatio: 10.6,
            ReferenceAreaCm2At90Kg: 680.0,
            ReferenceSpanMmAt90Kg: 850.0,
            TaperRatio: 0.30,
            SweepQuarterChordDeg: 2.2,
            ArchAngleDeg: -3.2,
            WashoutDeg: -0.45,
            RootProfileId: "cfdw-glide-root-115",
            MidProfileId: "cfdw-dw-105",
            TipProfileId: "cfdw-tip-ramp-084",
            RootThicknessRatio: 0.104,
            MidThicknessRatio: 0.094,
            TipThicknessRatio: 0.084,
            CitedRuleIds: ["K3D-SEC-01", "K3D-SEC-07", "K3D-ARCH-02", "K3D-TWIST-02", "K3D-MFG-01"]),

        new(
            Id: "pressure-recovery-ar12",
            DisplayName: "Pressure-Recovery High-Aspect (AR 12)",
            Discipline: "downwind",
            InspirationFamily: "Thin pressure-recovery HM freeride/downwind class",
            Description: "Smooth pressure-recovery profile stack on an AR 12 planform with drooped tips balancing fast upwind VMG and effortless open-ocean swell linking.",
            Outline: PlanformOutline.LowSweepHighCamber,
            Arch: ArchFamily.Gull,
            AspectRatioMin: 11.0,
            AspectRatioMax: 12.6,
            ReferenceAspectRatio: 12.0,
            ReferenceAreaCm2At90Kg: 685.0,
            ReferenceSpanMmAt90Kg: 910.0,
            TaperRatio: 0.27,
            SweepQuarterChordDeg: 2.5,
            ArchAngleDeg: -3.0,
            WashoutDeg: -0.40,
            RootProfileId: "cfdw-dw-105",
            MidProfileId: "cfdw-dw-092",
            TipProfileId: "cfdw-tip-ramp-084",
            RootThicknessRatio: 0.100,
            MidThicknessRatio: 0.088,
            TipThicknessRatio: 0.082,
            CitedRuleIds: ["K3D-SEC-02", "K3D-SEC-07", "K3D-PLAN-01", "K3D-ARCH-02", "K3D-MFG-01"]),

        new(
            Id: "inflected-surf-carver-ar87",
            DisplayName: "Swept Inflected-Tip Surf Carver (AR 8.5)",
            Discipline: "surf",
            InspirationFamily: "Swept surf outline with inflected breach-resistant outer tips",
            Description: "Moderate quarter-chord sweep paired with inflected and drooped outer wingtips so a breaching tip sheds air without ventilating mid-span lift.",
            Outline: PlanformOutline.SweptInflectedSurf,
            Arch: ArchFamily.Gull,
            AspectRatioMin: 7.8,
            AspectRatioMax: 9.4,
            ReferenceAspectRatio: 8.5,
            ReferenceAreaCm2At90Kg: 680.0,
            ReferenceSpanMmAt90Kg: 760.0,
            TaperRatio: 0.27,
            SweepQuarterChordDeg: 4.8,
            ArchAngleDeg: -4.6,
            WashoutDeg: -0.60,
            RootProfileId: "cfdw-surf-118",
            MidProfileId: "cfdw-surf-105",
            TipProfileId: "cfdw-tip-ramp-084",
            RootThicknessRatio: 0.108,
            MidThicknessRatio: 0.096,
            TipThicknessRatio: 0.084,
            CitedRuleIds: ["K3D-SEC-01", "K3D-SEC-09", "K3D-ARCH-02", "K3D-TWIST-02", "K3D-MFG-01"]),

        new(
            Id: "moustache-wave-carver-ar85",
            DisplayName: "Moustache Compound-Arch Carver (AR 8.6)",
            Discipline: "surf",
            InspirationFamily: "Compound W / moustache front-arch wave & bump-and-jump class",
            Description: "Inboard positive dihedral rise transitioning into drooped outer anhedral tips for crisp rail-to-rail roll response and whitewater tracking.",
            Outline: PlanformOutline.MoustacheSurf,
            Arch: ArchFamily.Moustache,
            AspectRatioMin: 8.0,
            AspectRatioMax: 9.8,
            ReferenceAspectRatio: 8.6,
            ReferenceAreaCm2At90Kg: 690.0,
            ReferenceSpanMmAt90Kg: 770.0,
            TaperRatio: 0.26,
            SweepQuarterChordDeg: 4.0,
            ArchAngleDeg: -4.5,
            WashoutDeg: -0.55,
            RootProfileId: "cfdw-surf-118",
            MidProfileId: "cfdw-surf-105",
            TipProfileId: "cfdw-tip-ramp-084",
            RootThicknessRatio: 0.108,
            MidThicknessRatio: 0.095,
            TipThicknessRatio: 0.084,
            CitedRuleIds: ["K3D-SEC-01", "K3D-SEC-09", "K3D-ARCH-02", "K3D-PLAN-02", "K3D-MFG-01"]),

        new(
            Id: "thin-speed-glider-ar97",
            DisplayName: "Thin-Bucket Speed & Upwind Glider (AR 9.7)",
            Discipline: "wingfoil-race",
            InspirationFamily: "Thin cruise-bucket high-speed freerace class",
            Description: "Elliptical low-drag speed wing with 8.2% mid-span cruise bucket and restrained -0.4 deg twist for 15-28 kn apparent-wind reaches.",
            Outline: PlanformOutline.Elliptical,
            Arch: ArchFamily.Anhedral,
            AspectRatioMin: 9.0,
            AspectRatioMax: 10.4,
            ReferenceAspectRatio: 9.7,
            ReferenceAreaCm2At90Kg: 690.0,
            ReferenceSpanMmAt90Kg: 820.0,
            TaperRatio: 0.29,
            SweepQuarterChordDeg: 3.0,
            ArchAngleDeg: -3.0,
            WashoutDeg: -0.40,
            RootProfileId: "cfdw-dw-105",
            MidProfileId: "cfdw-speed-082",
            TipProfileId: "cfdw-race-085",
            RootThicknessRatio: 0.102,
            MidThicknessRatio: 0.084,
            TipThicknessRatio: 0.082,
            CitedRuleIds: ["K3D-SEC-02", "K3D-SEC-08", "K3D-PLAN-01", "K3D-TWIST-02", "K3D-MFG-01"]),

        new(
            Id: "straight-median-pro-ar12",
            DisplayName: "Straight-Median Zero-Sweep Glider (AR 12)",
            Discipline: "wingfoil-race",
            InspirationFamily: "Zero-sweep straight-median ultra-thin HM/UHM race/DW class",
            Description: "Zero quarter-chord sweep along a straight median line eliminates pitch-roll coupling in high-speed turns while thin sections push cavitation above 27 kn.",
            Outline: PlanformOutline.StraightMedian,
            Arch: ArchFamily.Anhedral,
            AspectRatioMin: 11.2,
            AspectRatioMax: 13.0,
            ReferenceAspectRatio: 12.0,
            ReferenceAreaCm2At90Kg: 660.0,
            ReferenceSpanMmAt90Kg: 890.0,
            TaperRatio: 0.29,
            SweepQuarterChordDeg: 0.0,
            ArchAngleDeg: -2.5,
            WashoutDeg: -0.35,
            RootProfileId: "cfdw-dw-105",
            MidProfileId: "cfdw-race-085",
            TipProfileId: "cfdw-tip-ramp-084",
            RootThicknessRatio: 0.096,
            MidThicknessRatio: 0.085,
            TipThicknessRatio: 0.080,
            CitedRuleIds: ["K3D-SEC-02", "K3D-SEC-08", "K3D-PLAN-03", "K3D-TWIST-02", "K3D-MFG-01"]),

        new(
            Id: "straight-elliptic-surf-ar68",
            DisplayName: "Straight-Median Elliptical Surf (AR 6.8)",
            Discipline: "surf",
            InspirationFamily: "Zero-sweep elliptical dedicated wave-pocket carver class",
            Description: "Compact span and straight median line give neutral pitch stability across steep wave drops and tight vertical pocket turns.",
            Outline: PlanformOutline.StraightMedian,
            Arch: ArchFamily.Anhedral,
            AspectRatioMin: 6.2,
            AspectRatioMax: 8.0,
            ReferenceAspectRatio: 6.8,
            ReferenceAreaCm2At90Kg: 720.0,
            ReferenceSpanMmAt90Kg: 700.0,
            TaperRatio: 0.30,
            SweepQuarterChordDeg: 0.0,
            ArchAngleDeg: -4.2,
            WashoutDeg: -0.65,
            RootProfileId: "cfdw-surf-118",
            MidProfileId: "cfdw-surf-105",
            TipProfileId: "cfdw-dw-092",
            RootThicknessRatio: 0.112,
            MidThicknessRatio: 0.098,
            TipThicknessRatio: 0.088,
            CitedRuleIds: ["K3D-SEC-01", "K3D-PLAN-01", "K3D-ARCH-01", "K3D-TWIST-02", "K3D-MFG-01"]),

        new(
            Id: "bell-dw-endurance-ar10",
            DisplayName: "Prandtl Bell Downwind Endurance (AR 10.4)",
            Discipline: "downwind",
            InspirationFamily: "Root-bending-relieved Prandtl bell spanload endurance class",
            Description: "Shifts spanload slightly inboard to trim mast-root bending moment while keeping drooped outer tips lightly loaded at top speed.",
            Outline: PlanformOutline.Bell,
            Arch: ArchFamily.Gull,
            AspectRatioMin: 9.4,
            AspectRatioMax: 11.4,
            ReferenceAspectRatio: 10.4,
            ReferenceAreaCm2At90Kg: 730.0,
            ReferenceSpanMmAt90Kg: 870.0,
            TaperRatio: 0.27,
            SweepQuarterChordDeg: 3.4,
            ArchAngleDeg: -3.8,
            WashoutDeg: -0.45,
            RootProfileId: "cfdw-glide-root-115",
            MidProfileId: "cfdw-dw-092",
            TipProfileId: "cfdw-tip-ramp-084",
            RootThicknessRatio: 0.110,
            MidThicknessRatio: 0.092,
            TipThicknessRatio: 0.084,
            CitedRuleIds: ["K3D-SEC-05", "K3D-PLAN-02", "K3D-ARCH-02", "K3D-TWIST-02", "K3D-MFG-01"])
    ];

    public static WingfoilOutlinePreset? FindById(string? id)
    {
        if (string.IsNullOrWhiteSpace(id)) return null;
        string clean = id.Trim();
        return All.FirstOrDefault(p => string.Equals(p.Id, clean, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Matches any explicit outline, brand-class archetype cue, or aspect-ratio/arch description in free text
    /// to the closest clean-room <see cref="WingfoilOutlinePreset"/>.
    /// </summary>
    public static WingfoilOutlinePreset? MatchFromText(string? rawText, double? targetAr = null, string? discipline = null)
    {
        if (!string.IsNullOrWhiteSpace(rawText))
        {
            string t = rawText.Trim();
            foreach (var p in All)
            {
                if (t.Contains(p.Id, StringComparison.OrdinalIgnoreCase) ||
                    t.Contains(p.DisplayName, StringComparison.OrdinalIgnoreCase))
                    return p;
            }

            if (Regex.IsMatch(t, @"\b(?:solus|reflex(?:\s+glider|\s+center)?|ar\s*14)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
                return FindById("reflex-glider-ar14");
            if (Regex.IsMatch(t, @"\b(?:moustache|w[- ]?(?:shape|arch|dihedral)|surge)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
                return FindById("moustache-wave-carver-ar85");
            if (Regex.IsMatch(t, @"\b(?:nomad|sk8|inflected(?:\s+tip)?)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
                return FindById("inflected-surf-carver-ar87");
            if (Regex.IsMatch(t, @"\b(?:orca|pressure[- ]?recovery|eppler)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
                return FindById(targetAr is < 10.8 ? "high-camber-glider-ar106" : "pressure-recovery-ar12");
            if (Regex.IsMatch(t, @"\b(?:atlas|low[- ]?sweep\s+glider)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
                return FindById("high-camber-glider-ar106");
            if (Regex.IsMatch(t, @"\b(?:art\s*pro|fireball|straight[- ]?median|zero[- ]?sweep)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
                return FindById(targetAr is < 8.5 ? "straight-elliptic-surf-ar68" : "straight-median-pro-ar12");
            if (Regex.IsMatch(t, @"\b(?:spitfire)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
                return FindById("straight-elliptic-surf-ar68");
            if (Regex.IsMatch(t, @"\b(?:eagle)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
                return FindById("thin-speed-glider-ar97");
            if (Regex.IsMatch(t, @"\b(?:bell(?:\s+spanload)?)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
                return FindById("bell-dw-endurance-ar10");
        }

        if (targetAr.HasValue && double.IsFinite(targetAr.Value))
        {
            double ar = targetAr.Value;
            if (ar >= 12.6) return FindById("reflex-glider-ar14");
            if (ar >= 11.3) return FindById("pressure-recovery-ar12");
            if (ar <= 7.6) return FindById("straight-elliptic-surf-ar68");
        }

        string disc = (discipline ?? "").Trim().ToLowerInvariant();
        if (disc.Contains("surf") || disc.Contains("wave"))
            return FindById("inflected-surf-carver-ar87");
        if (disc.Contains("race"))
            return FindById("straight-median-pro-ar12");
        if (disc.Contains("downwind") || disc.Contains("pump"))
            return FindById("pressure-recovery-ar12");
        return FindById("high-camber-glider-ar106");
    }

    /// <summary>
    /// Computes calibrated modern HM/UHM wingfoil sizing priors for a given rider mass, kit mass, wind/release speed, and discipline.
    /// Accounts for pumped hand-wing takeoff unweighting (~18%) and apparent-wind cruise speed (1.45x release/wind speed),
    /// matching real-world <c>650 cm² @ 90+ kg in 10 kn wind</c> performance without inflating recommendations to 900-1,050 cm².
    /// </summary>
    public static WingfoilBenchmarkSizingPrior ComputeBenchmarkSizingPrior(
        string? discipline,
        double riderMassKg,
        double gearMassKg = 8.0,
        double statedLowSpeedOrWindKn = 10.0,
        double? targetAspectRatio = null,
        string? rawPromptHint = null,
        WaterRecord? water = null)
    {
        double clampedRider = Math.Clamp(double.IsFinite(riderMassKg) ? riderMassKg : 85.0, 40.0, 160.0);
        double clampedGear = Math.Clamp(double.IsFinite(gearMassKg) ? gearMassKg : 8.0, 0.0, 35.0);
        double totalLoadN = (clampedRider + clampedGear) * Gravity;

        var preset = MatchFromText(rawPromptHint, targetAspectRatio, discipline) ?? All[1];
        double ar = Math.Clamp(targetAspectRatio ?? preset.ReferenceAspectRatio, 5.5, 16.0);

        // When a brief states 8-11 kn (either 10 kn true wind or 8-10 kn pre-planing release), pumped hand-wing + board
        // strokes accelerate relative water flow to ~10.4-11.2 kn at release while unweighting ~18% of static load.
        double releaseWaterKn = Math.Max(statedLowSpeedOrWindKn, 10.4);
        if (statedLowSpeedOrWindKn > 11.2)
            releaseWaterKn = statedLowSpeedOrWindKn;

        double vReleaseMps = releaseWaterKn * KnotsToMps;
        double rho = (water ?? DisciplinePresets.DefaultSaltWater15C).Rho;
        double qRelease = 0.5 * rho * vReleaseMps * vReleaseMps;

        // Minimum area from pumped release physics (F_eff = 0.82 * W, CL_pump_max = 1.28):
        double physicsMinAreaCm2 = ((totalLoadN * PumpedHandWingLoadFactor) / Math.Max(1.0, qRelease * MaxPumpedReleaseCl)) * 10_000.0;

        // Linear rider-mass scaling anchored at 90 kg -> preset.ReferenceAreaCm2At90Kg (650-720 cm²):
        double massRatio = (clampedRider + clampedGear) / 98.0;
        double benchmarkTargetCm2 = preset.ReferenceAreaCm2At90Kg * (0.35 + 0.65 * massRatio);
        double targetAreaCm2 = Math.Clamp(Math.Max(physicsMinAreaCm2 * 1.05, benchmarkTargetCm2), 450.0, 1650.0);
        double minAreaCm2 = Math.Clamp(Math.Max(physicsMinAreaCm2 * 0.96, targetAreaCm2 * 0.88), 420.0, targetAreaCm2);
        double maxAreaCm2 = Math.Clamp(targetAreaCm2 * 1.16, targetAreaCm2, 1950.0);

        double targetAreaM2 = targetAreaCm2 / 10_000.0;
        double spanMm = Math.Round(Math.Sqrt(targetAreaM2 * ar) * 1000.0 / 5.0) * 5.0;

        // Steady 1g stall-floor water speed at CL = 1.12:
        double vSteadyMinMps = Math.Sqrt((2.0 * totalLoadN) / Math.Max(1.0, rho * targetAreaM2 * SteadyLowEndClCeiling));
        double steadyMinKn = vSteadyMinMps / KnotsToMps;

        // Apparent-wind on-foil cruise speed (~1.48x true wind / release speed, typically 14.5-17.5 kn in 10-12 kn wind):
        double cruiseKn = Math.Clamp(releaseWaterKn * 1.48, steadyMinKn + 2.5, 24.0);
        double vCruiseMps = cruiseKn * KnotsToMps;
        double qCruise = 0.5 * rho * vCruiseMps * vCruiseMps;

        double pumpedCl = (totalLoadN * PumpedHandWingLoadFactor) / Math.Max(1.0, qRelease * targetAreaM2);
        double cruiseCl = totalLoadN / Math.Max(1.0, qCruise * targetAreaM2);

        return new WingfoilBenchmarkSizingPrior(
            RecommendedAreaMinCm2: Math.Round(minAreaCm2, 0),
            RecommendedAreaTargetCm2: Math.Round(targetAreaCm2, 0),
            RecommendedAreaMaxCm2: Math.Round(maxAreaCm2, 0),
            RecommendedSpanMm: spanMm,
            RecommendedAspectRatio: Math.Round(ar, 2),
            EstimatedPumpReleaseWaterSpeedKn: Math.Round(releaseWaterKn, 1),
            EstimatedSteady1GMinSpeedKn: Math.Round(steadyMinKn, 1),
            EstimatedApparentWindCruiseKn: Math.Round(cruiseKn, 1),
            EffectivePumpedReleaseCl: Math.Round(pumpedCl, 3),
            SteadyCruiseCl: Math.Round(cruiseCl, 3),
            MatchedPresetId: preset.Id);
    }

    /// <summary>
    /// Builds a certified <see cref="MultiSectionWingSpec"/> from a <see cref="WingfoilOutlinePreset"/> scaled to optional
    /// target area (<c>m²</c>) and span (<c>m</c>), enforcing <see cref="TipChord.MinimumMeters"/> so every emitted wing certifies.
    /// </summary>
    public static MultiSectionWingSpec CreateWingSpec(
        WingfoilOutlinePreset preset,
        double? targetAreaM2 = null,
        double? targetSpanMeters = null,
        double teThicknessMm = 0.50)
    {
        ArgumentNullException.ThrowIfNull(preset);
        double areaM2 = targetAreaM2 is { } a && double.IsFinite(a) && a >= 0.025 && a <= 0.35
            ? a
            : preset.ReferenceAreaCm2At90Kg / 10_000.0;
        double spanM = targetSpanMeters is { } s && double.IsFinite(s) && s >= 0.35 && s <= 1.80
            ? s
            : Math.Sqrt(areaM2 * preset.ReferenceAspectRatio);

        double kappa = RecipeSeeder.Kappa(preset.TaperRatio);
        double rootChordM = Math.Clamp(areaM2 / Math.Max(0.10, spanM * kappa), 0.055, 0.38);
        double minTipM = TipChord.MinimumMeters(rootChordM);
        double tipChordM = Math.Clamp(rootChordM * preset.TaperRatio, minTipM, rootChordM);

        SpanStationSpec[] stations =
        [
            new("root", 0.0, preset.RootProfileId, preset.RootThicknessRatio),
            new("55%", 0.55, preset.MidProfileId, preset.MidThicknessRatio),
            new("tip", 1.0, preset.TipProfileId, preset.TipThicknessRatio)
        ];

        return new MultiSectionWingSpec(
            WingName: preset.DisplayName,
            SpanMeters: Math.Round(spanM, 4),
            RootChordMeters: Math.Round(rootChordM, 5),
            TipChordMeters: Math.Round(tipChordM, 5),
            PlanformOutline: preset.Outline,
            ArchFamily: preset.Arch,
            ArchAngleDeg: preset.ArchAngleDeg,
            SweepQuarterChordDeg: preset.SweepQuarterChordDeg,
            WashoutDeg: preset.WashoutDeg,
            Stations: stations,
            TeThicknessMm: Math.Max(MultiSectionRecipeSeeder.MinTeFloorMm, teThicknessMm));
    }

    /// <summary>
    /// Emits certified <c>FoilDSL 4.3</c> bytes for <paramref name="preset"/>, preserving an existing open wing's span and
    /// approximate area when <paramref name="existingFoilDsl"/> is supplied (unless explicit overrides are passed).
    /// </summary>
    public static MultiSectionSeedResult SeedFromPreset(
        WingfoilOutlinePreset preset,
        byte[]? existingFoilDsl = null,
        double? overrideAreaM2 = null,
        double? overrideSpanMeters = null)
    {
        ArgumentNullException.ThrowIfNull(preset);
        double? areaM2 = overrideAreaM2;
        double? spanM = overrideSpanMeters;

        if (existingFoilDsl is { Length: > 0 } && (!areaM2.HasValue || !spanM.HasValue))
        {
            var parsed = FoilSource.Parse(existingFoilDsl);
            if (parsed.IsParsed)
            {
                var est = WingEstimates.From(existingFoilDsl, "outline-preset", 0);
                areaM2 ??= est.AreaSquareMeters;
                if (!spanM.HasValue)
                {
                    // Recompute target span from preset's ReferenceAspectRatio so selecting an AR 14 or AR 8.5 outline
                    // actually expresses that outline's aspect-ratio character on the current wing's area!
                    spanM = Math.Clamp(Math.Sqrt(areaM2.Value * preset.ReferenceAspectRatio), 0.45, 1.45);
                }
            }
        }

        var spec = CreateWingSpec(preset, areaM2, spanM);
        // The turned tip takes up to a hundredth of the area, or three where the drawn tip is wide. All chords grow by that share, so the area stays.
        double area = MultiSectionRecipeSeeder.EmitFoilDsl(spec).AreaSquareMeters;
        spec = spec with { TurnsTip = true };
        var wing = MultiSectionRecipeSeeder.EmitFoilDsl(spec);
        for (int pass = 0; pass < 3 && Math.Abs(area / wing.AreaSquareMeters - 1) > 1e-5; pass++)
        {
            double share = area / wing.AreaSquareMeters;
            spec = spec with { RootChordMeters = share * spec.RootChordMeters, TipChordMeters = share * spec.TipChordMeters };
            wing = MultiSectionRecipeSeeder.EmitFoilDsl(spec);
        }
        return wing;
    }
}
