using System.Globalization;
using CfdWorkbench.Analysis.NeuralFoil;
using CfdWorkbench.Core;
using CfdWorkbench.Core.Notebook;
using CfdWorkbench.Core.Studio;

namespace CfdWorkbench.Analysis;

/// <summary>Analysis copy and fixed tier labels. COPY-206…239 are proposed in DESIGN.md §7.</summary>
public static class Labels
{
    public const string NoResult = "No analysis yet. Set the conditions, then Evaluate."; // COPY-206
    public const string NoPolar = "Unavailable — no polar method installed"; // COPY-210
    public const string PayloadFailed = "Unavailable — run payload failed its check"; // COPY-211
    public const string VlmChip = "VLM + strip · local calculation"; // COPY-213
    public const string EstimatorChip = "Estimator · local calculation"; // COPY-214
    public const string EstimatorNotValidated = "estimator, not validated"; // A3D-COPY-27, COPY-550, the wing estimator method label
    public const string PolarChip = "Polar · local calculation"; // COPY-215
    public static string LatticeStep(string curve, double spanMm) => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"The lattice cannot resolve the {curve} at {spanMm:0} mm from the root, read on 24 and 48 strips a half. The drag is not valid."); // COPY-2468
    public const string OutsideLattice = "outside the verified lattice family"; // COPY-216, operator proposal
    public const string VerifiedLattice = "Verified fixture family: rectangular and elliptic planforms; ±20° dihedral at 32 × 4 cosine span, uniform chord (F-8); 45° sweep, AR 5, at 4 × 1 uniform (F-16); 4% camber at 32/64/128 × 4 cosine/cosine (F-18); 1° washin at 32/64/128 × 4 cosine/cosine (F-19); F-6 order at 32/64/128 × 4 cosine span, uniform chord; F-21 at 16 × 4 cosine/cosine per half"; // COPY-217, operator proposal
    // COPY-218 and COPY-219 are retired (Ruling 92); their rows stay in DESIGN.md and no string survives here.
    public const string TipNotJudged = "Not judged — tip strip"; // COPY-220, approved Ruling 92 (the state of Rulings 78 and 88 D13)
    public const string TipBlendNotJudged = "Not judged — tip blend"; // RTIP2-COPY-13, proposed (hydrodynamics review C1)
    public const string TipCornersDisclosure = "Rounded tip corners change the planform outline only. VLM follows the rounded outline with a flat wake that does not roll up. Strips inside the corner blends are not judged: the flow there is three-dimensional and strip theory does not hold. Section Re in the blends can fall below the polar's 5 × 10⁴ bracket."; // RTIP2-COPY-10, COPY-955
    /// <summary>A run with fewer strips than this inside any corner blend is outside the verified lattice family (spec A5.5).</summary>
    public const int MinBlendStrips = 6;
    public const string RoundedTipCapNotice = "3D rounded tip cap is geometric fairing only; tip-vortex roll-up and cap drag are not modelled in VLM/strip."; // COPY-941 (RTIP-COPY-07), approved operator 2026-11-27
    public const string TipChordUnderMinimumTemplate = "Unavailable — tip chord under the minimum (<min>). The tip is not certified for analysis."; // COPY-241, Ruling 94
    public static string TipChordUnderMinimum(double rootChordMeters) =>
        TipChordUnderMinimumTemplate.Replace("<min>", TipChord.Format(rootChordMeters));
    public const string Inside = "inside the method envelope"; // COPY-221
    public const string Outside = "outside the method envelope"; // COPY-222
    public const string FixedVlmDeep = "attached flow; no stall; no ventilation; deep water"; // COPY-223
    public const string FixedVlmNoDepth = "attached flow; no stall; no ventilation; free surface not modelled"; // COPY-224
    public const string NotModelledSet = "Not modelled: ventilation, junctions, unsteady, tip-vortex cavitation, surface state; separation only as “Section-based inference”."; // COPY-225
    public const string NotModelledUnset = "Not modelled: free surface, ventilation, junctions, unsteady, tip-vortex cavitation, surface state; separation only as “Section-based inference”."; // COPY-226
    public const string StructuralList = "Not assessed: take-off, pumping, breach and slam, ventilation shock, impact, fatigue."; // COPY-227
    public const string TipDepthMissing = "Unavailable — station depth not recorded"; // COPY-228
    public const string ThicknessMissing = "Unavailable — root thickness not recorded"; // COPY-229
    public const string NearFieldFlag = "Near-field diagnostics flagged outside the verified lattice family"; // COPY-231
    public const string EBelowBand = "e below 0.85; result remains available"; // COPY-232, no cause attributed
    public const string EAboveOne = "1 < e ≤ 1.02 at 64 × 4 — small lattice bias (~+0.01); result remains available"; // COPY-233
    public const string EAboveLatticeCheck = "e above 1 — check the lattice"; // COPY-240, no cause claimed
    public const string NoVcrit = "Unavailable — needs −Cp_min"; // COPY-234
    public const string StripWidthMissing = "Unavailable — strip width not recorded; vector omitted"; // COPY-235
    // simplify: working copy for the unheld-revision note (HIST); ceiling one string, upgrade when a copy ruling names it.
    public const string FeedRevisionNotHeld = "Unavailable — this run's geometry revision is not held by this session; verdicts, stations and normals omitted";
    public const string BodyAxes = "Body axes: +x aft, +y starboard, +z up; lift and drag in wind axes"; // COPY-236
    public const string RootMoment = "Root bending moment about the root plane; positive sense about +x"; // COPY-237
    public const string ChartBasis = "Spanwise loading Cl·c/c̄ vs η; dashed elliptic reference at the same CL"; // COPY-238
    public const string StripHeader = "Strip of wing run (α_eff) · η"; // COPY-239

    // A3d Compare copy (design a3d-compare.md 6). Each constant carries its A3D-COPY id and the DESIGN.md section 7 id it maps to.
    public const string CompareTab = "Compare"; // A3D-COPY-1, COPY-522
    public const string CompareRunsCommand = "Compare runs…"; // A3D-COPY-2, COPY-523
    public const string CompareTiersCommand = "Compare with estimator"; // A3D-COPY-3, COPY-524; also the empty-state button
    public const string BaseRunLabel = "Base run"; // A3D-COPY-4, COPY-525
    public const string ComparedRunLabel = "Compared run"; // A3D-COPY-4, COPY-526
    public const string NeedsTwoRuns = "Compare needs two Completed runs. Evaluate another revision, or compare with the estimator."; // A3D-COPY-6, COPY-528
    public const string NoUncertainty = "none — no tier reports its uncertainty"; // A3D-COPY-11, COPY-533
    public const string EstimatorENotCompared = "Not compared — the estimator assumes elliptic loading (e = 1)"; // A3D-COPY-11b, COPY-534
    public const string CompareFootnote = "Each value is its own run's result. Nothing is averaged or ranked."; // A3D-COPY-12, COPY-535
    public const string RecordStored = "Comparison recorded"; // A3D-COPY-13, COPY-536
    public const string RecordRead = "Comparison read — recorded earlier"; // A3D-COPY-14, COPY-537
    public const string HistoricalCompareNote = "Historical runs compare as recorded: δ is between the two stored results."; // A3D-COPY-15, COPY-538
    public const string LoadNote = "Same q · S_ref: L and D_i differ by the same fraction as CL and CDi."; // A3D-COPY-16, COPY-539
    public const string FailedRunCompare = "A failed run has no values to compare. Choose a Completed run."; // A3D-COPY-17, COPY-540
    public const string RunFailedCheck = "Unavailable — a compared run failed its check"; // A3D-COPY-18, COPY-541
    public const string RecordNoLongerReproduces = "Unavailable — Discrepancy record no longer reproduces from its runs"; // A3D-COPY-19, COPY-542
    public const string EvaluatingEstimator = "Evaluating the estimator…"; // A3D-COPY-20, COPY-543
    public const string UndefinedBaseZero = "Undefined — base value is 0"; // A3D-COPY-21, COPY-544
    public const string UndefinedE = "Undefined — e is ill-conditioned here (CL or CDi undefined or below its floor)"; // A3D-COPY-28, COPY-551
    public const string EstimatorCdiNote = "includes the estimator's elliptic loading assumption (e = 1)"; // A3D-COPY-26, COPY-549

    /// <summary>A3D-COPY-5 (COPY-527): "r&lt;n&gt; · &lt;tier&gt; · α &lt;a&gt;° · V &lt;v&gt; &lt;unit&gt; · &lt;Current | Historical&gt;".</summary>
    public static string PickerOption(int ordinal, string tier, double alphaDeg, double speed, string unit, bool current) =>
        $"r{ordinal} · {tier} · α {alphaDeg.ToString("0.##", CultureInfo.InvariantCulture)}° · V {speed.ToString("0.##", CultureInfo.InvariantCulture)} {unit} · {(current ? "Current" : "Historical")}";
    /// <summary>A3D-COPY-7 (COPY-529).</summary>
    public static string DeltaBlockedReference(string fields) => $"Δ blocked — reference quantities differ: {fields}. Inputs are shown side by side; no difference is computed.";
    /// <summary>A3D-COPY-8 (COPY-530): fields from the operating point only.</summary>
    public static string DeltaBlockedPoint(string fields) => $"Δ blocked — the runs are at different operating points: {fields}. Inputs are shown side by side; no difference is computed.";
    /// <summary>A3D-COPY-25 (COPY-548).</summary>
    public static string DeltaBlockedWater(string fields) => $"Δ blocked — the runs use different water: {fields}. Inputs are shown side by side; no difference is computed.";
    /// <summary>AF-COPY-1 (COPY-611): the notice of a reference-only block.</summary>
    public static string DeltaBlockedReferenceDimensional(string fields) => $"Coefficient Δ blocked — reference quantities differ: {fields}. L and D_i are compared: same operating point and water.";
    public const string ReferenceDiffersCell = "Blocked — reference differs"; // AF-COPY-2, COPY-612
    public const string ENotComparedSpan = "Not compared — e depends on each wing's own span (b_ref)"; // AF-COPY-3, COPY-613
    public const string DimensionalNote = "Each run's own q · S_ref. Derived, not stored."; // AF-COPY-4, COPY-614
    /// <summary>AF-COPY-5 (COPY-615): the headline of a reference-only pair.</summary>
    public static string DimensionalHeadline(string delta) => $"Revisions compared: δ L = {delta} at the same operating point — reference quantities differ";
    /// <summary>
    /// AF-COPY-6 (COPY-616): the &lt;floor&gt; slot of A3D-COPY-22 on an L or D_i cell. The L cell carries the first clause and the D_i cell the second.
    /// </summary>
    public static string DimensionalFloorLift(string newtons, string unit) => $"{newtons} {unit} (CL floor 1E-4 × q × S_ref of the base)";
    public static string DimensionalFloorDrag(string newtons, string unit) => $"{newtons} {unit} (CDi floor 1E-6 × q × S_ref of the base)";
    public const string DimensionalNotRecorded = "Comparison shown — not recorded: reference quantities differ"; // AF-COPY-7, COPY-617
    /// <summary>A3D-COPY-9 (COPY-531), the spec's tier headline; δ is CL's, in the shown orientation.</summary>
    public static string TiersHeadline(string delta) => $"Tiers disagree: δ = {delta} — Discrepancy record stored · value preferred by reported uncertainty: {NoUncertainty}";
    /// <summary>A3D-COPY-10 (COPY-532a: the revision headline).</summary>
    public static string RevisionsHeadline(string delta) => $"Revisions compared: δ CL = {delta} — Discrepancy record stored";
    /// <summary>A3D-COPY-22 (COPY-545).</summary>
    public static string UndefinedBelowFloor(string floor) => $"Undefined — base value below the comparison floor ({floor})";
    /// <summary>A3D-COPY-23 (COPY-546).</summary>
    public static string NotRecorded(string reason, string code) => $"Comparison not recorded — {reason} ({code}). No difference is shown.";
    /// <summary>A3D-COPY-24 (COPY-547).</summary>
    public static string QuantityUnavailable(string quantity, string runLabel) => $"Unavailable — {quantity} not computed in {runLabel}";
    /// <summary>A3D-COPY-29 (COPY-552).</summary>
    public static string RuleUnknown(string id, string version) => $"Unavailable — Discrepancy record uses a compare rule this version does not know ({id} {version})";

    public static string Chip(Tier tier) => tier switch
    {
        Tier.Estimator => EstimatorChip,
        Tier.Polar => PolarChip,
        Tier.VlmStrip => VlmChip,
        _ => throw new ArgumentOutOfRangeException(nameof(tier))
    };

    public const string TamperedNote = "The stored run no longer matches its content hash. It is kept in the file and not shown. Evaluate to compute a new run."; // COPY-274
    public const string ChartXTitle = "η (root → tip)"; // COPY-275
    public const string ChartYTitle = "Cl·c/c̄ (–)"; // COPY-276
    public const string ChartLegend = "dashed: elliptic, same CL"; // COPY-277
    public const string ChartSeries = "VLM + strip"; // COPY-278
    public const string HistoricalChip = "Historical · VLM + strip"; // COPY-279

    /// <summary>COPY-280 form: "&lt;speed&gt; &lt;unit&gt; · &lt;water&gt; &lt;temperature&gt; °C · as the band", from the live conditions.</summary>
    public static string ConditionsSummary(double speedMetersPerSecond, WaterRecord water, Units units) =>
        ConditionsSummary(speedMetersPerSecond, water, UnitPreferences.ScientificLegacy(units));

    public static string ConditionsSummary(double speedMetersPerSecond, WaterRecord water, UnitPreferences prefs) =>
        Number(Speed(speedMetersPerSecond, prefs), "0.##") +
        " " + SpeedUnit(prefs) + " · " +
        (OperatingPoints.IsIntermediateSalinity(water.SalinityGPerKg)
            ? string.Create(CultureInfo.InvariantCulture, $"{water.SalinityGPerKg:0.#####} g/kg")
            : water.SalinityGPerKg > 0 ? "salt" : "fresh") + " " +
        Number(water.TemperatureC, "0.#") + " °C · as the band";

    /// <summary>Formats a water temperature number in decimal notation without exponent, matching COPY-1940.</summary>
    public static string WaterTemperatureNumber(double temperatureC)
    {
        string withUnit = WaterTemperatureText.Of(new FoilReqQty(temperatureC, "C"));
        return withUnit.EndsWith(" °C", StringComparison.Ordinal) ? withUnit[..^3] : withUnit;
    }

    /// <summary>Three-state water field origin label: typed, from project, or default.</summary>
    public static string WaterFieldSourceLabel(WaterFieldSource source) => source switch
    {
        WaterFieldSource.Typed => "typed",
        WaterFieldSource.Project => "from project",
        _ => "default"
    };

    /// <summary>Water kind wording: Fresh water, Salt water, or the stated intermediate salinity in g/kg.</summary>
    public static string WaterKindLabel(double salinityGPerKg)
    {
        if (salinityGPerKg <= 1e-9) return "Fresh water";
        if (!OperatingPoints.IsIntermediateSalinity(salinityGPerKg)) return "Salt water";
        return string.Create(CultureInfo.InvariantCulture, $"Salinity {salinityGPerKg:0.#####} g/kg");
    }

    /// <summary>Full water source wording for Run, Sweep and tooltips, distinguishing typed, from project, and default.</summary>
    public static string WaterSource(WaterSelection selection)
    {
        ArgumentNullException.ThrowIfNull(selection);
        return string.Create(CultureInfo.InvariantCulture,
            $"{WaterKindLabel(selection.Water.SalinityGPerKg)} ({WaterFieldSourceLabel(selection.SalinitySource)}), {WaterTemperatureText.Of(new FoilReqQty(selection.Water.TemperatureC, "C"))} ({WaterFieldSourceLabel(selection.TemperatureSource)})");
    }

    /// <summary>Compact inline note for the Analysis conditions band: shows stated intermediate salinity and origin (typed / from project / default).</summary>
    public static string WaterBandNote(WaterSelection selection)
    {
        ArgumentNullException.ThrowIfNull(selection);
        string source = selection.SalinitySource == selection.TemperatureSource
            ? WaterFieldSourceLabel(selection.SalinitySource)
            : $"kind {WaterFieldSourceLabel(selection.SalinitySource)}, temp {WaterFieldSourceLabel(selection.TemperatureSource)}";
        return selection.IsIntermediateSalinity
            ? string.Create(CultureInfo.InvariantCulture, $"{selection.Water.SalinityGPerKg:0.#####} g/kg · {source}")
            : source;
    }

    public const double KnotsPerMeterSecond = 1.9438444924406;
    public const double StandardGravity = 9.80665;
    public const double KilogramsForcePerNewton = 1.0 / StandardGravity;

    public const string WingDragLabel ="Drag (Wing only)"; // COPY-354, Ruling 109
    public const string WingDragNote = "Wing only: induced (VLM + strip) plus profile (polar). Not a total."; // COPY-330
    public const string WingDragNotIncluded = "Not included: junction, mast, wave, spray"; // COPY-356

    /// <summary>The h/c below which the free surface is not modelled (the Depth basis row, COPY-224/226 under Ruling 101 3a).</summary>
    public const double DeepWaterHc = 5;

    /// <summary>
    /// The COPY-70 form, "Unavailable — &lt;reason&gt;" (COPY-250). A reason code with an approved text (Ruling 116, COPY-266, 305..310,
    /// 334..352, 378..383) reads that text whole; any other reason is the caller's own sentence.
    /// </summary>
    public static string UnavailableBecause(string reason) => ReasonTexts.TryGetValue(reason, out string? text) ? text : "Unavailable — " + reason;

    // ---- DX: the Section tab and the polar displays (Rulings 108, 113, 116) ----
    public const string EstimatorLabelDeep = "inviscid + turbulent-friction bound; deep water; steady · inviscid; no boundary layer"; // COPY-293
    public const string EstimatorLabelNoDepth = "inviscid + turbulent-friction bound; free surface not modelled; steady · inviscid; no boundary layer"; // COPY-293 variant, DX row 3
    public const string CpLegend = "Cp · vik pinned at 0"; // COPY-294 (the −a to +b range is appended)
    public static string SectionCaption(double eta) => "Section · η " + Number(eta); // COPY-406
    public static string CpMinMarker(double cp, double x, string side) => // COPY-407
        "Cp_min " + Number(cp, "0.00").Replace('-', '−') + " · x/c " + Number(x, "0.000") + " · " + side;
    public const string AxisPlate = "x/c 0 → 1"; // COPY-409
    /// <summary>COPY-408: <paramref name="margin"/> is "clear of", "inside" or "at or past"; the speed is shown in the unit of <paramref name="units"/>.</summary>
    public static string ProfileCavitation(double sigma, double cpMin, string margin, double marginPercent, double vcritMetersPerSecond, Units units) =>
        ProfileCavitation(sigma, cpMin, margin, marginPercent, vcritMetersPerSecond, UnitPreferences.ScientificLegacy(units));

    public static string ProfileCavitation(double sigma, double cpMin, string margin, double marginPercent, double vcritMetersPerSecond, UnitPreferences prefs) =>
        "σ " + Number(sigma, "0.00") + " · −Cp_min " + Number(-cpMin, "0.00") + " · " + margin + " the " + Number(marginPercent, "0") +
        " % margin · V_crit " + Number(Speed(vcritMetersPerSecond, prefs), "0.0") + " " + SpeedUnit(prefs);

    public static double Speed(double metersPerSecond, Units units) => units == Units.Imperial ? metersPerSecond * KnotsPerMeterSecond : metersPerSecond;
    public static string SpeedUnit(Units units) => units == Units.Imperial ? "kn" : "m/s";
    public static double Speed(double metersPerSecond, UnitPreferences prefs) =>
        (prefs.SpeedMode == SpeedUnitMode.Knots || prefs.System == Units.Imperial) ? metersPerSecond * KnotsPerMeterSecond : metersPerSecond;
    public static string SpeedUnit(UnitPreferences prefs) =>
        (prefs.SpeedMode == SpeedUnitMode.Knots || prefs.System == Units.Imperial) ? "kn" : "m/s";
    public static double SpeedToMetersPerSecond(double shownSpeed, UnitPreferences prefs) =>
        (prefs.SpeedMode == SpeedUnitMode.Knots || prefs.System == Units.Imperial) ? shownSpeed / KnotsPerMeterSecond : shownSpeed;

    public static double Force(double newtons, Units units) => units == Units.Imperial ? newtons * LbfPerNewton : newtons;
    public static string ForceUnit(Units units) => units == Units.Imperial ? "lbf" : "N";
    public static double Force(double newtons, UnitPreferences prefs) => prefs.ForceMode == ForceUnitMode.WeightEquivalent
        ? (prefs.System == Units.Imperial ? newtons * LbfPerNewton : newtons * KilogramsForcePerNewton)
        : Force(newtons, prefs.System);
    public static string ForceUnit(UnitPreferences prefs) => prefs.ForceMode == ForceUnitMode.WeightEquivalent
        ? (prefs.System == Units.Imperial ? "lb" : "kg")
        : ForceUnit(prefs.System);
    public static double ForceToNewtons(double shownForce, UnitPreferences prefs) => prefs.ForceMode == ForceUnitMode.WeightEquivalent
        ? (prefs.System == Units.Imperial ? shownForce / LbfPerNewton : shownForce * StandardGravity)
        : (prefs.System == Units.Imperial ? shownForce / LbfPerNewton : shownForce);

    public static double Depth(double meters, Units units) => units == Units.Imperial ? meters / FeetPerMeter : meters;
    public static string DepthUnit(Units units) => units == Units.Imperial ? "ft" : "m";
    public static double Depth(double meters, UnitPreferences prefs) => Depth(meters, prefs.System);
    public static string DepthUnit(UnitPreferences prefs) => DepthUnit(prefs.System);

    /// <summary>Plain-English validation messages for operating-point input contract codes (F-29).</summary>
    public static string InputErrorMessage(string code) => code switch
    {
        "ANA-INPUT-SPEED" => "Enter a positive finite speed.",
        "ANA-INPUT-ALPHA" => "Enter a finite angle of attack α.",
        "ANA-INPUT-DEPTH" => "Enter a positive depth h_ref, or leave blank.",
        "ANA-INPUT-PRESSURE" => "Atmospheric pressure must be positive.",
        "ANA-INPUT-LOAD" => "Design load must be positive.",
        "ANA-INPUT-WATER" => "Choose a valid water temperature and salinity.",
        _ => "Check the operating-point inputs."
    };
    public const string ClPanel = "cl (panel)"; // COPY-295
    public const string CmQuarter = "Cm c/4"; // COPY-296
    public const string AlphaL0Panel = "α_L0 (panel)"; // COPY-297
    public const string CdBoundLabel = "Cd (turbulent bound)"; // COPY-337
    public const string CdBoundNote = "Fully turbulent friction bound (ITTC-1957) at this Re; a bound, not a polar value"; // DX row 7
    public const string MarginLabel = "15 % margin — practitioner assumption, not sourced"; // COPY-300
    public const string CavClear = "Clear — σ is above −Cp_min plus the margin"; // COPY-301
    public const string CavInside = "Inside the margin — σ is above −Cp_min but within the margin"; // COPY-302
    public const string CavPossible = "Possible — σ is at or below −Cp_min; speed is above V_crit"; // COPY-303
    public const string DepthNotSet = "Unavailable — depth not set"; // COPY-45
    public const string CdNonPositive = "Undefined — CD ≤ 0"; // COPY-230
    public const string SigmaLabel = "σ (cavitation number)"; // COPY-359
    public const string CpMinLabel = "−Cp_min"; // COPY-360
    public const string VcritLabel = "V_crit (inception speed)"; // COPY-361
    public const string UnderreadMeasured = "Cp_min under-read, 200 vs 400 panels"; // COPY-311
    public const string Provisional = "Provisional — Cp_min under-read at this station is above 10 % (200 vs 400 panels)"; // COPY-312
    public const string UnderreadNotMeasured = "Cp_min under-read not measured at this station (200 panels only)"; // COPY-384, Ruling 113
    public const string CpNoProfile = "Unavailable — no accepted section profile at this station"; // COPY-357
    public const string CpSolveFailed = "Unavailable — the panel solve failed at this station. Evaluate again."; // COPY-358
    public const string PolarSurrogate = "surrogate, relative to XFOIL, checked at NACA 0012 pre-stall only"; // COPY-313
    public const string SurrogateAccuracy = "XFOIL-class surrogate; accuracy relative to XFOIL, not experiment"; // COPY-66
    public const string ConfidenceNotRecorded = "analysis_confidence: not recorded"; // spec A5.3
    private static readonly string CheckedRe = Power(NeuralFoilPolarSource.ReynoldsMin) + " to " + Power(NeuralFoilPolarSource.ReynoldsMax);
    public static string BracketInside { get; } = $"Inside the range checked against XFOIL (α −6° to 6°, Re {CheckedRe}, Ncrit 2, 4, 9, NACA 0012)"; // COPY-318, Ruling 427
    public const string BracketLabel = "Polar bracket:"; // COPY-326
    public const string OverlayMenu = "Overlay a section ▾"; // COPY-327
    public const string ProfileDragNote = "Profile drag from the polar at α_eff, both Ncrit; band, not a prediction"; // COPY-328
    public const string PolarNotComputed = "Unavailable — not computed"; // tripped surface band (spec A5.3)
    public const string TotalDragMissingWithProfile = "Unavailable — missing: junction, mast, wave, spray"; // COPY-331
    public const string DeltaVsLattice = "Δ vs lattice Cl_local"; // COPY-324
    public const string DeltaVsLatticeNote = "polar cl at α_eff against the lattice, a per-strip consistency check"; // COPY-325
    public const string BucketLegend = "σ required and V_crit against Cl · dot: this operating point"; // COPY-366
    public const string FindTarget = "Target CL", FindBracket = "Bracket", FindIterations = "Iterations", // COPY-367..372
        FindStopped = "Stopped because", FindBasis = "Basis", FindPolarLimit = "Polar limit";
    public const string ClMaxLimit = "attached-flow polar limit, not measured stall; pumping not modelled"; // spec ANA-05
    public static string StationName(double eta, bool governing) => governing // COPY-394, COPY-395 (Ruling 118)
        ? $"Governing cavitation station · η {Number(eta, "0.###")} (no strip selected)"
        : $"Selected strip · η {Number(eta, "0.###")}";
    public const string SectionDocumentTitle = "Section"; // COPY-404 (Ruling 125)
    public const string OpenInMainArea = "Open in main area"; // COPY-405 (Ruling 125)
    public const string FindNeedsInput ="Enter a target CL and an ordered α bracket."; // COPY-396 (Ruling 118)
    public const string FindRunning = "Finding…"; // COPY-397 (Ruling 118)
    public static string LowConfidenceStrips(int strips) => $"Low confidence — analysis_confidence below 0.5 at {strips} strips"; // COPY-399 (Ruling 118)

    public static string LowConfidence(double? confidence) => confidence is { } value // COPY-316
        ? $"Low confidence — analysis_confidence {Number(value, "0.00")} is below 0.5. Computed and flagged, never refused; not an error bar."
        : "Low confidence — analysis_confidence is below 0.5. Computed and flagged, never refused; not an error bar.";
    public static string Confidence(double value) => $"analysis_confidence {Number(value, "0.00")} · advisory, not an error bar"; // COPY-315
    public static string CstResidual(double max, double rms) => // COPY-317
        $"CST fit residual: max {Sci(max)} c · RMS {Sci(rms)} c (shape residual, not an aerodynamic error)";
    /// <summary>COPY-410, Ruling 144 (the run sentence keeps COPY-252 and its strip count): the wing cavitation line's suffix when <paramref name="count"/> tip stations were left out; empty for none.</summary>
    public static string TipNotJudgedSuffix(int count) => count > 0 ? $"; {count} {(count == 1 ? "station" : "stations")} {TipNotJudged}" : "";
    public static string StationCavitationLine(double eta, double depth, int count) => // COPY-304
        $"Governing station: η {Number(eta, "0.###")} · depth {Number(depth, "0.###")} m · smallest σ / (−Cp_min) of {count} stations";
    public static string StationsShown(int shown, int judged) => $"{shown} of {judged} stations shown — solved, governing and selected"; // COPY-411 (Ruling 147)
    public static string CpMinWhere(double x, string side, int stations) => // DX row 8
        $"at x/c {Number(x, "0.###")} on the {side} surface · {stations} stations · three trailing-edge panels per side excluded";
    public static string ReInside(double re, double min, double max) => $"Re_local {Sci(re)} inside {Sci(min)} to {Sci(max)}"; // COPY-322
    public static string ReOutside(double re, double min, double max) => // COPY-323
        $"Re_local {Sci(re)} outside the polar’s Re range {Sci(min)} to {Sci(max)} — cd not extrapolated";
    public static string CdMissingAt(int strips) => $"Unavailable — cd missing at {strips} strips; the estimator bound is not substituted"; // COPY-329
    public static string FoundAlpha(double alpha, double target) => $"α {Number(alpha, "0.00")}° meets CL {Number(target, "0.###")} within 1 %"; // COPY-332
    public static string NoAlpha(string reason) => $"Find α found no α — {reason}. Nothing was extrapolated."; // COPY-333
    public static string TransitionLegend(string revision, double re) => $"Transition x_tr/c, upper and lower · Ncrit 2 and 4 · {revision} · Re {Sci(re)}"; // COPY-365
    public static string BracketOutsideAlpha(double alpha) => $"Outside the checked range — α {Number(alpha, "0.00")}° is beyond ±6°. Computed, not validated."; // COPY-319
    public static string BracketOutsideRe(double re) => $"Outside the checked range — Re {Sci(re)} is beyond {CheckedRe}. Computed, not validated."; // COPY-362
    public static string BracketOutsideNcrit(double ncrit) => $"Outside the checked range — Ncrit {Number(ncrit, "0.##")} is beyond 2 to 9. Computed, not validated."; // COPY-363
    public const string BracketOutsideFamily = "Outside the checked range — the surrogate is checked on NACA 0012 only. Computed, not validated."; // COPY-364
    /// <summary>The one line of a wing drag above the checked range (Ruling 425). The pair never stands without the sentence that it is no error band.</summary>
    public static string FlaggedWingDrag(double knots, FlaggedSectionDrag drag) => string.Create(CultureInfo.InvariantCulture, // COPY-2360
        $"At {knots:0.##} kn: front wing drag {drag.DragNcrit2N:0.0} N or {drag.DragNcrit4N:0.0} N, computed, not validated. " +
        $"The two numbers assume a more and a less disturbed inflow (Ncrit 2 and 4); they are not an error band. " +
        $"The widest chords are at Reynolds number {drag.HighestReynolds:#,0}, above {NeuralFoilPolarSource.ReynoldsMax:#,0}, where the checked data ends. The verdict and targets do not use it.");
    public static string NoDragAboveBound(double knots, double re) => string.Create(CultureInfo.InvariantCulture, // COPY-2361
        $"No drag at {knots:0.##} kn: Reynolds number {re:#,0} is above {FlaggedSectionDrag.ReynoldsBound:#,0}, where the calculation stops.");
    public static string FlaggedDragBasis { get; } = string.Create(CultureInfo.InvariantCulture, // COPY-2362; docs/proof/fr091-section-range/README.md, R7b
        $"Above Reynolds number {NeuralFoilPolarSource.ReynoldsMax:#,0} the section drag was compared with XFOIL on one section only, NACA 0012. At {FlaggedSectionDrag.ReynoldsBound:#,0}, " +
        $"37 of 39 points agree, the worst within 1.2 % in drag; XFOIL gave no value at the other two. The network was trained on XFOIL, so this is agreement with its own reference, not with a measurement. The points are at angles from −6° to 6°. No error is known for another section, and none for the wing drag.");
    public static string TrainingAlpha(double alpha) => $"Unavailable — α {Number(alpha, "0.00")}° is outside the surrogate’s training range (−27.9° to 28.6°)"; // COPY-320
    public static string TrainingRe(double re) => $"Unavailable — Re {Sci(re)} is outside the surrogate’s training range (1 × 10² to 1 × 10¹⁰)"; // COPY-348
    public static string TrainingNcrit(double ncrit) => $"Unavailable — Ncrit {Number(ncrit, "0.##")} is outside the surrogate’s training range (0 to 18)"; // COPY-349
    // COPY-921 (proposed, supersedes COPY-321's 3.6 × 10⁻⁴ c limit to match NeuralFoilPolarSource.MaxCstResidual = 0.00065)
    private const string CstLimitDisplay = "6.5 × 10⁻⁴";
    public static string CstOverLimit(double residual) => $"Unavailable — section fit residual {Sci(residual)} c exceeds the limit {CstLimitDisplay} c"; // COPY-921

    /// <summary>The five Find α no-root reasons (COPY-373..377), keyed by the termination or source code that names them.</summary>
    public static string FindReason(string code, double? hOverC = null, int? iterations = null) => code switch
    {
        "ANA-FIND-MAX-ITERATIONS" => $"the search stopped after {iterations ?? 0} iterations without converging", // COPY-398 (Ruling 118)
        "ANA-FIND-NO-SIGN-CHANGE" => "CL never reaches the target in the bracket", // COPY-373
        "ANA-POLAR-NOT-CONVERGED" => "the polar did not converge", // COPY-374
        "ANA-POLAR-LOW-CONFIDENCE" => "polar confidence is below the floor", // COPY-375
        "ANA-POLAR-RE-OUTSIDE" => "Re is outside the polar's range", // COPY-376
        "ANA-FIND-DEPTH-BELOW-FLOOR" => $"the foil is too shallow (h/c below {Number(hOverC ?? DeepWaterHc, "0.##")})", // COPY-377
        _ => code
    };

    /// <summary>Why a wing has no drag though it has a lift: the first strip without a section drag. It holds no count of strips, because a count in a text that grounds a reply would support other numbers (V-26).</summary>
    public static string DragNotAssessed(IReadOnlyList<Core.StripLoad> strips) => "Not assessed: a part of the wing has no section drag, because " + // COPY-1955
        FindReason(strips.SelectMany(s => new[] { s.CdNcrit2, s.CdNcrit4 }).FirstOrDefault(v => v.Value is null)?.UnavailableReason ?? "the drag could not be computed");
    /// <summary>The note under a lift and drag chart for the points without a drag.</summary>
    public static string DragGapNote(IEnumerable<string> at, string unit, string reason) => $"Drag at {string.Join(", ", at)} {unit}: {reason}"; // COPY-2364

    /// <summary>Compact scientific form used by the approved strings: 1.09 × 10⁻⁴.</summary>
    public static string Sci(double value)
    {
        if (value == 0 || !double.IsFinite(value)) return Number(value, "0.##");
        int power = (int)Math.Floor(Math.Log10(Math.Abs(value)));
        double mantissa = value / Math.Pow(10, power);
        const string digits = "⁰¹²³⁴⁵⁶⁷⁸⁹";
        string exponent = string.Concat(Math.Abs(power).ToString(CultureInfo.InvariantCulture).Select(c => digits[c - '0']));
        return Number(mantissa, "0.00") + " × 10" + (power < 0 ? "⁻" : "") + exponent;
    }

    /// <summary>A round limit without its zeros: 5 × 10⁴, 10⁶.</summary>
    private static string Power(double value) => Sci(value) is var text && text.StartsWith("1.00 × ", StringComparison.Ordinal) ? text[7..] : text.Replace(".00 ", " ", StringComparison.Ordinal);

    private const string ProgramFault = "Unavailable — the polar could not be computed for this section. This is a program fault; the run is kept."; // COPY-352

    /// <summary>
    /// Every reason code that can reach a cell, with its approved whole text (Rulings 108 and 116). This is the one lookup:
    /// approval of a changed text is a change to this table and to nothing else.
    /// </summary>
    public static IReadOnlyDictionary<string, string> ReasonTexts { get; } = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["ANA-SPEED-NOT-POSITIVE"] = "Undefined — speed ≤ 0", // COPY-266
        [Core.StripLoad.TipProvisionalReason] = TipNotJudged, // COPY-220, Ruling 142: every station reads the tip strip
        ["ANA-CAV-PV-MISSING"] = "Unavailable — vapour pressure missing", // COPY-305
        ["ANA-CAV-DEPTH-NOT-SET"] = DepthNotSet, // COPY-45
        ["ANA-CAV-SURFACE-PIERCING"] = "Unavailable — local station is surface piercing", // COPY-306
        ["ANA-CAV-WATER-INVALID"] = "Unavailable — water is invalid", // COPY-307
        ["ANA-CAV-DEPTH-INVALID"] = "Unavailable — local depth is invalid", // COPY-308
        ["ANA-CAV-NO-SUCTION"] = "Undefined — −Cp_min ≤ 0", // COPY-309
        ["ANA-CAV-PRESSURE-NONPOSITIVE"] = "Undefined — static pressure does not exceed vapour pressure", // COPY-310
        ["ANA-DRAG-UNAVAILABLE"] = "Unavailable — drag could not be computed. Evaluate again.", // COPY-334
        ["ANA-WING-RATIO-UNAVAILABLE"] = "Unavailable — wing drag is missing or zero, so CL/CD can't be formed.", // COPY-335
        ["ANA-WING-ONLY-RATIO"] = "Wing only: lift over wing drag. Not a craft CL/CD.", // COPY-336
        ["ANA-SECTION-ITTC1957-BOUND"] = CdBoundLabel, // COPY-337
        ["ANA-TOTAL-DRAG-MISSING-INDUCED"] = "Unavailable — induced drag is missing.", // COPY-338
        ["ANA-TOTAL-DRAG-MISSING-PROFILE"] = "Unavailable — missing: profile, junction, mast, wave, spray", // COPY-339
        ["ANA-TOTAL-DRAG-MISSING-JUNCTION-MAST-WAVE-SPRAY"] = TotalDragMissingWithProfile, // COPY-331
        ["ANA-PROFILE-DRAG-MISSING-STRIPS"] = "Unavailable — the run has no strips.", // COPY-340
        ["ANA-INDUCED-DRAG-MISSING-STRIPS"] = "Unavailable — the run has no strips.", // COPY-340
        ["ANA-PROFILE-DRAG-MISSING-WIDTH"] = "Unavailable — a strip width is not recorded.", // COPY-341
        ["ANA-INDUCED-DRAG-MISSING-WIDTH"] = "Unavailable — a strip width is not recorded.", // COPY-341
        ["ANA-ROOT-MOMENT-MISSING-WIDTH"] = "Unavailable — a strip width is not recorded.", // COPY-341, Ruling 116 (4)
        ["ANA-PROFILE-DRAG-NONFINITE"] = "Unavailable — a drag sum is not a finite number. Evaluate again.", // COPY-342
        ["ANA-INDUCED-DRAG-NONFINITE"] = "Unavailable — a drag sum is not a finite number. Evaluate again.", // COPY-342
        ["ANA-POLAR-PROFILE-MISSING"] = "Unavailable — no section profile for this strip.", // COPY-343
        ["ANA-POLAR-UNAVAILABLE"] = "Unavailable — the polar gave no result for this strip.", // COPY-344
        ["ANA-POLAR-CD-UNAVAILABLE"] = "Unavailable — the polar gave no drag value at this strip.", // COPY-345
        ["ANA-POLAR-METHOD-MISMATCH"] = "Unavailable — the stored polar was made with another method or profile. Evaluate to compute a new run.", // COPY-346
        ["ANA-POLAR-REVISION-MISSING"] = "Unavailable — the section revision for this polar is not held by this session.", // COPY-347
        ["ANA-POLAR-REVISION-MISMATCH"] = "Unavailable — the section revision for this polar is not held by this session.", // COPY-347
        ["ANA-POLAR-PROFILE-HASH"] = "Unavailable — the section revision for this polar is not held by this session.", // COPY-347
        ["ANA-POLAR-SECTION-UNVALIDATED"] = "Unavailable — this section family is not covered by the surrogate.", // COPY-350
        ["ANA-POLAR-NOT-CONVERGED"] = "Unavailable — the polar did not converge at this strip.", // COPY-351
        ["ANA-POLAR-NONFINITE"] = ProgramFault, ["ANA-POLAR-INPUT"] = ProgramFault, ["ANA-POLAR-CST-INPUT"] = ProgramFault, // COPY-352
        ["ANA-POLAR-CST-FIT"] = ProgramFault, ["ANA-POLAR-WEIGHTS-MISSING"] = ProgramFault, ["ANA-POLAR-WEIGHTS-HASH"] = ProgramFault,
        ["ANA-POLAR-WEIGHTS-FORMAT"] = ProgramFault,
        ["ANA-POLAR-NONCOMPUTABLE"] = $"Unavailable — section fit residual exceeds the limit {CstLimitDisplay} c", // COPY-921 without its fixture value
        ["ANA-POLAR-ALPHA-OUTSIDE"] = "Unavailable — α is outside the surrogate’s training range (−27.9° to 28.6°)", // COPY-320 without its fixture value
        ["ANA-POLAR-RE-OUTSIDE"] = $"Unavailable — Re is outside the checked range of the section drag ({CheckedRe})", // COPY-2363
        ["ANA-POLAR-NCRIT-OUTSIDE"] = "Unavailable — Ncrit is outside the surrogate’s training range (0 to 18)", // COPY-349 without its fixture value
        ["ANA-POLAR-VALUE-MISSING"] = "Unavailable — the polar gave no value for this row.", // COPY-382
        ["ANA-OSWALD-UNDEFINED"] = "Unavailable — e is undefined when CL or induced drag is zero.", // COPY-378
        ["ANA-CENTRE-OF-LIFT-UNDEFINED"] = "Unavailable — no centre of lift when total lift is zero.", // COPY-379
        ["ANA-REFERENCE-AREA-MISSING"] = "Unavailable — reference area is zero or missing.", // COPY-380
        ["ANA-INDUCED-DRAG-MISSING-AREA"] = "Unavailable — reference area is zero or missing.", // COPY-380, the same cause
        ["ANA-FORCE-NOT-FINITE"] = "Unavailable — a force is not a finite number. Evaluate again.", // COPY-381
        ["ANA-VERDICT-MISSING"] = "Unavailable — no verdict was stored for this run. Evaluate again.", // COPY-383
        ["ANA-POLAR-LOW-CONFIDENCE"] = "Low confidence — analysis_confidence is below 0.5. Computed and flagged, never refused; not an error bar." // COPY-316
    };

    /// <summary>COPY-223 only when depth is set and no station is shallower than h/c 5; otherwise COPY-224.</summary>
    public static string FixedVlm(bool deepWater) => deepWater ? FixedVlmDeep : FixedVlmNoDepth;
    /// <summary>COPY-225 only when depth is set and no station is shallower than h/c 5; otherwise COPY-226.</summary>
    public static string NotModelled(bool deepWater) => deepWater ? NotModelledSet : NotModelledUnset;

    public static bool DefaultLattice(RunSettings settings) => settings.NSpanPerHalf == 64 && settings.NChord == 4
        && settings.SpanSpacing == "cosine" && settings.ChordSpacing == "cosine";

    public static string LatticeClaim(RunSettings settings) => DefaultLattice(settings) ? VerifiedLattice : OutsideLattice;

    /// <summary>The lattice claim for a run on a rounded-corner wing: <paramref name="fewestBlendStrips"/> is the fewest strips inside any blend (null: no blend).</summary>
    public static string LatticeClaim(RunSettings settings, int? fewestBlendStrips) =>
        fewestBlendStrips < MinBlendStrips ? OutsideLattice : LatticeClaim(settings);

    /// <summary>True for a strip excluded from judgement as the tip strip (Ruling 78) or a corner-blend strip (RTIP2-COPY-13).</summary>
    public static bool IsNotJudged(StripLoad strip) =>
        strip.Provisional && strip.ProvisionalReason is StripLoad.TipProvisionalReason or StripLoad.BlendProvisionalReason;

    /// <summary>The not-judged text for a provisional reason: RTIP2-COPY-13 for a blend strip, COPY-220 otherwise.</summary>
    public static string NotJudged(string? reason) => reason == StripLoad.BlendProvisionalReason ? TipBlendNotJudged : TipNotJudged;

    public static string NotJudged(SectionStationResult station) => station.BlendNotJudged ? TipBlendNotJudged : TipNotJudged;

    /// <summary>Ruling 142 (2)'s suffix, with the blend stations counted under RTIP2-COPY-13.</summary>
    public static string NotJudgedSuffix(SectionTierResult tier) =>
        TipNotJudgedSuffix(tier.TipNotJudgedCount - tier.BlendNotJudgedCount) + BlendNotJudgedSuffix(tier.BlendNotJudgedCount);

    private static string BlendNotJudgedSuffix(int count) =>
        count > 0 ? $"; {count} {(count == 1 ? "station" : "stations")} {TipBlendNotJudged}" : "";

    public static string Verdict(StripLoad strip, double alphaL0Deg, double sweepDeg)
    {
        if (strip.Provisional) return NotJudged(strip.ProvisionalReason);
        StripVerdict verdict = MethodRecord.JudgeStrip(strip.AlphaEff, alphaL0Deg, strip.ClLocal, sweepDeg);
        return verdict.Text;
    }

    public static string Number(double value, string format = "0.###") => value.ToString(format, CultureInfo.InvariantCulture);

    // ---- SFV: Lift and Drag vectors on the Section profile (Rulings 127, 128, 130; the 16 approved labels, COPY-SF1..SF16) ----
    public const double LbfPerNewton = 1 / 4.4482216152605, FeetPerMeter = 0.3048;
    /// <summary>The Units switch for a force per span: N/m to lbf/ft (or kg/m to lb/ft under weight-equivalent force mode).</summary>
    public static double ForcePerSpan(double newtonsPerMeter, Units units) => units == Units.Imperial ? newtonsPerMeter * LbfPerNewton * FeetPerMeter : newtonsPerMeter;
    public static double ForcePerSpan(double newtonsPerMeter, UnitPreferences prefs) => prefs.ForceMode == ForceUnitMode.WeightEquivalent
        ? (prefs.System == Units.Imperial ? newtonsPerMeter * LbfPerNewton * FeetPerMeter : newtonsPerMeter * KilogramsForcePerNewton)
        : ForcePerSpan(newtonsPerMeter, prefs.System);
    /// <summary>N·m/m to lbf·ft/ft. A moment per span has the dimension of a force, so 1 N·m/m = 0.224809 lbf·ft/ft (not 0.737562).</summary>
    public static double MomentPerSpan(double newtonMetersPerMeter, Units units) => units == Units.Imperial ? newtonMetersPerMeter * LbfPerNewton : newtonMetersPerMeter;
    public static string ForcePerSpanUnit(Units units) => units == Units.Imperial ? "lbf/ft" : "N/m";
    public static string ForcePerSpanUnit(UnitPreferences prefs) => prefs.ForceMode == ForceUnitMode.WeightEquivalent
        ? (prefs.System == Units.Imperial ? "lb/ft" : "kg/m")
        : ForcePerSpanUnit(prefs.System);
    public static string MomentPerSpanUnit(Units units) => units == Units.Imperial ? "lbf·ft/ft" : "N·m/m";

    /// <summary>Three significant figures, trailing zeros kept so the precision reads (479, 0.230, 1230); a minus sign is U+2212.</summary>
    public static string Sig3(double value)
    {
        if (value == 0) return "0.00";
        double a = Math.Abs(value);
        for (int pass = 0; pass < 2; pass++)
        {
            int magnitude = (int)Math.Floor(Math.Log10(a));
            double step = Math.Pow(10, magnitude - 2), rounded = Math.Round(a / step, MidpointRounding.AwayFromZero) * step;
            if ((int)Math.Floor(Math.Log10(rounded)) != magnitude) { a = rounded; continue; }
            string text = magnitude >= 2 ? rounded.ToString("0", CultureInfo.InvariantCulture)
                : rounded.ToString("0." + new string('0', 2 - magnitude), CultureInfo.InvariantCulture);
            return (value < 0 ? "−" : "") + text;
        }
        return Number(value, "G3");
    }
    private static string Signed(double value, string format) => Number(value, format).Replace('-', '−');

    public static string LiftLabel(double value, Units units) => "L′ " + Sig3(ForcePerSpan(value, units)) + " " + ForcePerSpanUnit(units) + " (lattice)"; // COPY-SF1
    public static string LiftScale(double shown, Units units) => "1 c = " + Number(shown, "0.###") + " " + ForcePerSpanUnit(units) + ", fixed per run"; // COPY-SF1
    public static string FreeStream(double alphaGeoDeg) => "V∞ at α_geo " + Signed(alphaGeoDeg, "0.00") + "°"; // COPY-SF2
    public static string LocalInflow(double alphaEffDeg) => "local inflow α_eff " + Signed(alphaEffDeg, "0.00") + "°"; // COPY-SF3
    public const string LocalInflowWhy = "tilts the flow by α_i"; // COPY-SF3
    public static string AnchorCp(double xOverC) => "CP (lattice) · x/c " + Signed(xOverC, "0.00"); // COPY-SF4
    public const string AnchorQuarter = "c/4 · arrows start here · x_cp Undefined"; // COPY-SF5
    public const string AnchorQuarterNotResolved = "c/4 · arrows start here · x_cp not resolved"; // COPY-SF22 (Ruling 162): SF5 at 1 chordwise panel
    public static string AnchorQuarterFor(bool momentResolved) => momentResolved ? AnchorQuarter : AnchorQuarterNotResolved;
    /// <summary>
    /// The couple's number, one definition for the profile label and the strip-table row. A couple below <see cref="RoundOffFloor"/> of its
    /// scale <paramref name="scale"/> (q c², N) is floating-point residue, not a physical value, and prints as zero does ("0.00").
    /// </summary>
    public static string CoupleValue(double couple, double scale, Units units) =>
        Sig3(Math.Abs(couple) < RoundOffFloor * scale ? 0 : MomentPerSpan(couple, units));
    // assume: double round-off in the lattice solve is many orders below 1e-9 of q c²; confirmed by the measured residue at nc = 1
    // (couple/q c² = 1.2e-17, docs/proof/num/red-first.md); if false, a real small couple would show as 0.00.
    private const double RoundOffFloor = 1e-9;
    public static string CoupleLabel(double value, double scale, Units units) => "M′ c/4 (lattice) " + CoupleValue(value, scale, units) + " " + MomentPerSpanUnit(units); // COPY-SF6
    public static string ProfileDragLabel(double low, double high, Units units, int multiple, bool lowConfidence) => // COPY-SF7, SF10
        "D′ profile (polar, Ncrit 2–4) " + DragBand(low, high, units) + " " + ForcePerSpanUnit(units) + " · ×" + multiple + (lowConfidence ? " " + LowConfidenceSuffix : "");
    public static string InducedDragLabel(double value, Units units, int multiple) => // COPY-SF8
        "D′ induced, lifting-line share (lattice) " + Sig3(ForcePerSpan(value, units)) + " " + ForcePerSpanUnit(units) + " · ×" + multiple;
    public static string TotalDragLabel(double value, Units units, int multiple) => // COPY-SF9
        "D′ profile + induced (band centre), free-stream axes " + Sig3(ForcePerSpan(value, units)) + " " + ForcePerSpanUnit(units) + " · ×" + multiple;
    public static string DragBand(double low, double high, Units units) => Sig3(ForcePerSpan(low, units)) + "–" + Sig3(ForcePerSpan(high, units));
    public const string LowConfidenceSuffix = "· low confidence"; // COPY-SF10 (first words of COPY-316)
    public const string FlaggedSuffix = "· flagged"; // COPY-SF10 (the table suffix)
    public const string StripTableHeading = "Wing strip, per span; not the wing total"; // COPY-SF11
    public const string ClLatticeRow = "Cl_local (lattice)", ClPanelRow = "cl (panel, 2D inviscid at α_eff)", CmPanelRow = "Cm c/4 (panel, 2D inviscid)", // COPY-SF12
        AlphaGeoRow = "α_geo", AlphaEffRow = "α_eff (lattice)", AlphaIRow = "α_i (lattice)", XcpRow = "x_cp/c (lattice)", LiftRow = "L′ (lattice)",
        CoupleRow = "M′ c/4 (lattice)", ProfileDragRow = "D′ profile (polar, Ncrit 2–4)", InducedDragRow = "D′ induced (lattice)",
        TotalDragRow = "D′ profile + induced (band centre), free-stream axes";
    public static string LatticeBias(int nChord) => $"lattice, {nChord} chordwise {(nChord == 1 ? "panel" : "panels")}; biased forward at low lift"; // COPY-SF17 (Ruling 131)
    public static string XcpRowLabel(int nChord) => "x_cp/c (" + RowBasis(nChord) + ")";
    public static string CoupleRowLabel(int nChord) => "M′ c/4 (" + RowBasis(nChord) + ")";
    // Ruling 161 (COPY-SF21): at 1 chordwise panel the row labels drop the bias suffix, since the value is no number at all
    private static string RowBasis(int nChord) => SectionForces.IsMomentResolved(nChord) ? LatticeBias(nChord) : "lattice, 1 chordwise panel";
    public const string MomentNotResolved = "Not resolved · 1 chordwise panel"; // COPY-SF18 (Ruling 161): x_cp/c and M′ c/4 values at 1 chordwise panel
    public const string CoupleLabelNotResolved = "M′ c/4 (lattice) " + MomentNotResolved; // COPY-SF19 (Ruling 161): the profile couple label at 1 chordwise panel
    public const string NotResolvedPlaceNote = "With one chordwise panel the lattice can't resolve the centre of pressure or the pitching moment, so the arrows start at the quarter chord and no couple is drawn."; // COPY-SF20 (Ruling 161)
    public const string XcpNearZeroLift = "Undefined · near zero lift: |cl| is below 0.05"; // COPY-SF13
    public const string XcpOffSection = "Undefined · the centre of pressure is off the section"; // COPY-SF14
    public const string CouplePlaceNote = "The centre of pressure is undefined here, so the arrows start at the quarter chord and the pitching-moment couple is drawn."; // COPY-SF15
    private static string SaveFailed(string cause, string code, string tail) => $"Save failed: {cause} ({code}) — the previous file is intact and your changes are kept. {tail}"; // COPY-31 (Ruling 134), cause per COPY-412 to 422 (Ruling 155)
    public const string SaveUnavailable = "Saving isn't available on this system yet — your changes are kept in this session."; // COPY-31W (Ruling 134)
    public const string SaveUnavailableWindows = "CFD Workbench can't save to this location or over this file. Your changes are kept in this session. Use Save As to choose a local folder."; // COPY-589 (Ruling 253 W2-Q2 a)
    // Open refusals by cause (track WF, wave 2; COPY-641 approved by Rulings 265 and 266 and replaces the retired COPY-590; COPY-642 to 646 are proposed: the operator approves the wording).
    // The store reports a location, a name or path, a linked file and an unsupported system under the one code DOC-UNSUPPORTED-PERSISTENCE, so one sentence names them all.
    public const string OpenUnavailableWindows = "CFD Workbench can't open this file from here. It may be in a folder or on a drive that CFD Workbench can't use safely, such as a network, removable, linked or cloud-synced folder, or its name or path may be one CFD Workbench can't use. The file hasn't been changed. Copy the project to a local folder, give it a short plain name, and open it from there."; // COPY-641 (DR-DS-5)
    public const string OpenUnavailableOther = "CFD Workbench can't open this file safely from this location. The file hasn't been changed. Copy the project to a local folder and open it from there."; // COPY-642
    public const string OpenChanged = "The file changed, or another program was using it, while CFD Workbench was reading it. CFD Workbench didn't change it. Try opening it again."; // COPY-643
    public const string OpenAccessDeniedMac = "CFD Workbench isn't allowed to read it. The file hasn't been changed. In File Explorer, right-click the file, choose Properties, then Security to check its permissions, or open another file."; // COPY-126 (approved)
    public const string OpenAccessDeniedWindows = "CFD Workbench isn't allowed to read it. The file hasn't been changed. In File Explorer, right-click the file, choose Properties, then Security to check its permissions, or open another file."; // COPY-645
    public const string SectionSaveUnavailable = "This system can't save to My sections safely. Nothing was saved."; // approved dialog sentence, off Windows
    public const string SectionSaveUnavailableWindows = "CFD Workbench can't save to the My sections folder safely (it may be in a network, removable, linked or cloud-synced folder). Nothing was saved."; // COPY-646
    public static string OpenUnavailable(bool windows) => windows ? OpenUnavailableWindows : OpenUnavailableOther;
    public static string OpenAccessDenied(bool windows) => windows ? OpenAccessDeniedWindows : OpenAccessDeniedMac;
    public static string SectionSaveUnavailableFor(bool storeAdmitted) => storeAdmitted ? SectionSaveUnavailableWindows : SectionSaveUnavailable;
    // Read-only Open from OneDrive (Ruling 259; design windows-store-recovery section 5). Proposed rows COPY-592 to 594: the operator approves the wording.
    public const string ReadOnlyTitleSuffix = "(read-only: opened from OneDrive)"; // COPY-592 (DS-COPY-1)
    public const string ReadOnlyNotice = "This project was opened from OneDrive, so it can't be saved there. Use Save As to save it in a local folder."; // COPY-593 (DS-COPY-2)
    public const string OpenCloudOnly = "This file is in OneDrive but isn't on this PC yet. The file hasn't been changed and wasn't downloaded. In OneDrive, choose \"Always keep on this device\" for it, or copy it to a local folder, then open it again."; // COPY-594 (DS-COPY-3)
    public const string SaveUncertain ="Save not confirmed: CFD Workbench couldn't tell whether the file was fully written (DOC-SAVE-UNCERTAIN). Your changes are kept and still marked unsaved. Retry to check the file, or Save As."; // COPY-421 (Ruling 155)

    /// <summary>The strip sentence for a refused or failed foil save: one cause row per code family (COPY-412 to 423, Ruling 155). An unknown code gets the generic row, which still carries the code.</summary>
    // ---- ST: store codes and copy (wave 3) ----
    public const string OpenGone = "It isn't where it was — it may have been moved, renamed or deleted. The file hasn't been changed."; // COPY-125; file-name headline and actions are rendered by StartView
    public const string OpenUnsupportedPlatform = "CFD Workbench can't open projects on this system. The file hasn't been changed."; // COPY-677, approved Ruling 268
    public const string OpenNotAFile = "This path is a folder. Choose a project file inside it. The folder hasn't been changed."; // COPY-678, approved Ruling 268
    public const string SaveNotAFile = "This path is a folder (DOC-NOT-A-FILE). Your changes are kept in this session. Use Save As to choose a project file name."; // COPY-679, approved Ruling 268
    public static string DriveRemedy(string path) => path.Length >= 2 && char.IsAsciiLetter(path[0]) && path[1] == ':'
        ? $" The refused path is on drive {path[..2]}. Choose a folder on a local NTFS drive." : ""; // COPY-680, approved Ruling 268; appended to approved location copy
    public static string SaveRefusal(string code, string path, string? unsupportedReason = null) => SaveRefusal(code) +
        (code == "DOC-UNSUPPORTED-PERSISTENCE" && unsupportedReason == "non-ntfs" && OperatingSystem.IsWindows() ? DriveRemedy(path) : "");

    public static string SaveRefusal(string code) => code switch
    {
        "DOC-UNSUPPORTED-PLATFORM" => SaveUnavailable, // keep approved COPY-31W
        "DOC-NOT-A-FILE" => SaveNotAFile,
        "DOC-UNSUPPORTED-PERSISTENCE" => OperatingSystem.IsWindows() ? SaveUnavailableWindows : SaveUnavailable,
        "DOC-SAVE-UNCERTAIN" => SaveUncertain,
        "DOC-IO" => SaveFailed("the disk couldn't be written", code, "Retry or Save As."), // COPY-412
        "DOC-DISK-FULL" => SaveFailed("the disk is full", code, "Free some space, then Retry or Save As."), // COPY-413
        "DOC-CONFLICT" => SaveFailed("the file is in use by another program, or it changed since you opened it", code, "Close the other program and Retry, or Save As."), // COPY-414
        "DOC-CANCELLED" => SaveFailed("the save was cancelled", code, "Retry or Save As."), // COPY-415
        "DOC-SAVE-PENDING" => SaveFailed("another save is still running", code, "Wait for it to finish, then Retry."), // COPY-416
        "DOC-CLOSED" => SaveFailed("this project was closed", code, "Open the project again."), // COPY-417
        "DOC-SIZE" => SaveFailed("the project is larger than CFD Workbench can save", code, "Save As won't help; remove content first."), // COPY-418
        "DOC-TYPE" => SaveFailed("the file name must end in .cfdw", code, "Choose another name."), // COPY-419
        "DSL-DRAFT-OWNED" or "DSL-INVALID-NUMERIC" => SaveFailed("a change is still in progress", code, "Finish or cancel the change, then Save."), // COPY-420
        "DOC-HASH" or "DOC-OPERATION" or "DOC-SAVE-CAPTURE" or "DOC-INTEGRITY" or "DOC-ID" or "DOC-EMPTY" =>
            SaveFailed("CFD Workbench's own check of the project data failed", code, "Retry; if it happens again, Save As and report it."), // COPY-422
        _ => $"Save failed: something unexpected stopped the save ({code}). Your changes are kept in this session. Check the file before relying on it, then Retry or Save As." // COPY-423
    };

    /// <summary>The fallback sentence for a refused edit or source (COPY-425 to 431, Ruling 155), used only when the code has no specific approved text.
    /// <paramref name="reason"/> is the detail of a DSL-IMPORT report (COPY-430); no other row takes it.</summary>
    public static string Refusal(string code, string? reason = null) => code switch
    {
        "DSL-LOCK" or "DSL-CURVE" or "DSL-GROUP-HANDLE" or "DSL-GROUP-NEIGHBOUR" or "DSL-GROUP-RANGE" or "DSL-GROUP-SPAN-SET" or "DSL-PROFILE-ORDER"
            or "DSL-PROFILE-CROSS" or "DSL-EDGES-CROSS" or "DSL-UNIT" or "DSL-GEOMETRY" or "DSL-TOLERANCE" or "DSL-TIP-CHORD-MIN" =>
            $"This change wasn't applied: the shape can't take it as entered ({code}). Nothing changed. Adjust it and try again.", // COPY-425
        "DSL-TARGET" or "DSL-PROFILE-TARGET" or "DSL-ID" or "DSL-CONFLICT" or "DSL-STALE" or "DSL-VALIDATION-BUSY" or "DSL-DRAFT-REUSED"
            or "DSL-CANCELLED" or "DOC-OPERATION-CONFLICT" =>
            $"This change wasn't applied: what it pointed at has changed or is busy ({code}). Nothing changed. Try again.", // COPY-426
        "DSL-SYNTAX" or "DSL-LEX" or "DSL-LEGACY" or "DSL-REFERENCE" or "DSL-INVALID" or "DSL-UNSUPPORTED" =>
            $"This source can't be accepted: it isn't valid foil source ({code}). The original is kept, read-only, and nothing was changed.", // COPY-427
        "DSL-VERSION" => $"This source can't be accepted: it was written for a version of the foil format this build doesn't read ({code}). The original is kept, read-only, and nothing was changed.", // COPY-428
        "DSL-LIMIT" => $"This source can't be accepted: it is larger than CFD Workbench can read ({code}). The original is kept, read-only, and nothing was changed.", // COPY-429
        "DSL-IMPORT" => $"This file can't be imported as a section ({code}){(string.IsNullOrWhiteSpace(reason) ? "" : " — " + reason)}. Nothing was changed.", // COPY-430
        _ => $"Something unexpected stopped this ({code}). Nothing changed." // COPY-431
    };

    private const string KeptUnsaved = " Your changes are kept and still marked unsaved. ";

    /// <summary>The status after an uncertain save whose file could not be read back (COPY-432, Ruling 158).</summary>
    public static string ReadBackFailed(string code) => $"Couldn't check the saved file ({code}).{KeptUnsaved}Retry, or use Save As."; // COPY-432
    /// <summary>The status when the retried save is not confirmed (COPY-433 with a code, COPY-434 for OK, which is never shown, Ruling 158).</summary>
    public static string RetryNotConfirmed(string code) => code == "OK"
        ? $"Save still not confirmed: the disk didn't confirm the file was stored.{KeptUnsaved}Retry, or use Save As." // COPY-434
        : $"Save still not confirmed ({code}).{KeptUnsaved}Retry, or use Save As."; // COPY-433
    public const string DiskChangedAfterSave = "The file on disk changed after this save was attempted. Your changes are kept and still marked unsaved. Use Save As to keep them without overwriting the other version."; // COPY-435 (Ruling 158)

    /// <summary>The status for a draft that cannot be certified (COPY-436 to 438, Ruling 158). <paramref name="station"/> is the station's display name;
    /// a draft that is not a section has none, and the sentence then starts "This shape". Certified never reaches here. With no reasons the " — reasons" clause is left out.</summary>
    public static string DraftUnavailable(GeometryStatus status, string? station, string code, string reasons)
    {
        string lead = station is null ? "This shape" : station + ": this shape";
        string because = string.IsNullOrWhiteSpace(reasons) ? "" : " — " + reasons;
        const string shown = " The last valid shape is still shown";
        return status switch
        {
            GeometryStatus.Invalid => $"{lead} isn't valid yet{because} ({code}).{shown}.", // COPY-436
            GeometryStatus.Unsupported => $"{lead} uses something CFD Workbench can't check yet{because} ({code}).{shown}.", // COPY-437
            _ => $"{lead} couldn't be checked in time ({code}).{shown}; keep editing or try again." // COPY-438 (NotAssessed)
        };
    }

    /// <summary>The status when drawing the accepted slice failed (COPY-439, Ruling 159). <paramref name="station"/> is the display name; none gives the sentence without it.</summary>
    public static string DrawFailed(string? station, string code) => station is null
        ? $"Couldn't draw this shape ({code}). The shape itself is unchanged." // COPY-439
        : $"{station}: couldn't draw this shape ({code}). The shape itself is unchanged."; // COPY-439

    /// <summary>The second line under an open failure's approved sentence (COPY-424, Ruling 155).</summary>
    public static string OpenCodeLine(string code) => "Code: " + code; // COPY-424
    // ---- HX: harness and small fixes (wave 3) ----
    /// <summary>The status receipt of Match the blend (SF2-COPY-7, COPY-628; DESIGN.md holds the row). Names, µm and η % as the strip shows them.</summary>
    public static string MatchReceipt(string station, string left, string right, double changeMeters, double atEta) =>
        string.Create(CultureInfo.InvariantCulture, $"Matched {station} to the blend of {left} and {right}. Largest change {changeMeters * 1e6:F2} µm at η {atEta * 100:F1} %. Thickness: keep current."); // COPY-628
    public static readonly string[] VectorKey = ["V∞", "Local inflow", "Lift", "Drag, profile (cap: Ncrit 2–4 band)", "Drag, induced", "Pitching-moment couple"]; // COPY-SF16

    // ---- SC1: catalog row states (wave 3, DR-INV-2 a) ----
    public const string CatalogTagNotInBuild = "not in this build"; // COPY-647, approved Ruling 268
    public const string CatalogTagPending = "pending"; // COPY-648, approved Ruling 268
    public const string CatalogTagCiteOnly = "cite only"; // COPY-649, approved Ruling 268
    public const string CatalogPreviewFault = "The preview couldn't be computed. Nothing changed."; // COPY-650, approved Ruling 268
    public const string CatalogFittingThenReplace = "Fitting… Replace will follow."; // COPY-651, approved Ruling 268

    // ---- CF: compatible fit copy (wave 5, Rulings 73, 269, proposed COPY-686..688) ----
    /// <summary>COPY-686 (COPY-C1): persistent scope chip for a unique station section.</summary>
    public static string CompatibleScopeUnique(string station, string basisStation, string? otherAnchorStations = null)
    {
        string tail = string.IsNullOrWhiteSpace(otherAnchorStations)
            ? $"the wing blends on {basisStation}'s spacing"
            : $"the wing blends on {basisStation}'s spacing + {otherAnchorStations}'s anchors";
        return $"Only {station} uses this section · {tail}";
    }

    /// <summary>COPY-687 (COPY-C2): Properties Section block Blend row value when the copy is the identity.</summary>
    public const string CompatibleBlendIdenticalValue = "identical spacing";

    /// <summary>COPY-687 (COPY-C2): Properties Section block Blend row value when the copy is non-identity.</summary>
    public static string CompatibleBlendDeviationValue(double deviationMeters, double limitMeters, string basisStation) =>
        string.Create(CultureInfo.InvariantCulture,
            $"deviation {deviationMeters * 1e3:0.0000} mm, sampled (limit {limitMeters * 1e3:0.000} mm), on {basisStation}'s spacing");

    /// <summary>COPY-688 (COPY-C3): status-strip clause appended when a copy's blend match changed.</summary>
    public static string CompatibleStripClause(string station, double deviationMeters) =>
        string.Create(CultureInfo.InvariantCulture, $"{station} deviates {deviationMeters * 1e3:0.0000} mm on the blend (sampled).");

    // ---- SWP: Area 4 local-tier sweeps & performance curves (Ruling 271, COPY-706..727, LAB-01 clean) ----
    public const string SweepEmpty = "No sweep defined yet. Choose Angles × speeds or Goal-state points to preview cases."; // SWP-COPY-1, COPY-706
    public const string SweepSetupFooterNote = "Experiment setup defines and previews cases only. Queue hands an immutable version to Run."; // SWP-COPY-2, COPY-707
    public static string SweepDuplicateValue(string field, string value) => $"Duplicate value in {field}: {value}. Remove duplicates to enable Queue."; // SWP-COPY-3, COPY-708
    public static string SweepInvalidValue(string field, string value) => $"Invalid value in {field}: {value}. Enter finite numbers with valid units."; // SWP-COPY-4, COPY-709
    public static string SweepSpeedNonPositive(string value) => $"Speed must be greater than 0. Invalid entry: {value}."; // SWP-COPY-5, COPY-710
    public static string SweepCaseCapExceeded(int count, int cap) => $"Case count {count} exceeds the local sweep limit ({cap}). Narrow the grid or split into two sweeps."; // SWP-COPY-6, COPY-711
    public static string SweepPreviewOutOfDate(string whatChanged) => $"Preview out of date — {whatChanged}. Refresh preview before queueing."; // SWP-COPY-7, COPY-712
    public const string SweepEstimatedWallNotRecorded = "Estimated wall time: Not recorded"; // SWP-COPY-8, COPY-713
    public static string SweepEstimatedStorage(string size, string used) => $"Estimated storage: ≈ {size} (Inferred) · Document headroom: {used} / 32.0 MB"; // SWP-COPY-9, COPY-714
    public static string SweepQueuedBanner(string tier, int version) => $"Pinned to local · in-process ({tier}). Queued version v{version} is immutable."; // SWP-COPY-10, COPY-715
    public static string SweepRunningProgress(int k, int m) => $"Running {k} of {m} · local · in-process"; // SWP-COPY-11, COPY-716
    public static string SweepCancelledBanner(int k, int m) => $"Cancelled — {k} of {m} completed cases preserved; remaining cases stopped."; // SWP-COPY-12, COPY-717
    public static string SweepPartialCompletedBanner(int k, int m, int failed) => $"Completed ({k} of {m}) — {failed} failed case(s) shown as gaps. Select a gap to inspect or retry."; // SWP-COPY-13, COPY-718
    public static string SweepAllFailedBanner(int m) => $"Failed (0 of {m}) — no case completed. Inspect case reasons below before retrying."; // SWP-COPY-14, COPY-719
    public static string SweepGapAnnotation(string code, string reason) => $"Gap — case failed ({code}): {reason}. No line is drawn across a gap."; // SWP-COPY-15, COPY-720
    public static string SweepDocSizeStopped(int caseIndex) => $"Stopped before case {caseIndex}: document reached the 32.0 MB size limit (DOC-SIZE). Archive an older sweep or switch to Estimator."; // SWP-COPY-16, COPY-721
    public const string SweepCmSubtitle = "Cm about frame origin (root LE, c_ref = S/b, positive nose-up)"; // SWP-COPY-17, COPY-722
    public const string SweepCmUnavailableEstimator = "Unavailable — estimator does not compute pitching moment"; // SWP-COPY-18, COPY-723
    public const string SweepDragUnavailableEstimator = "Unavailable — estimator computes induced drag only (no viscous profile drag)"; // SWP-COPY-19, COPY-724
    public const string SweepNoGoalState = "No Goal state in this project yet — define one in Setup, or use Angles × speeds."; // SWP-COPY-20, COPY-725
    public const string SweepArchivedBanner = "Archived — definition and attempt history kept; unreachable strip data released for pruning at save."; // SWP-COPY-21, COPY-726
    public const string SweepPrunedCaseCell = "Unavailable — pruned at save (archived sweep). Re-run in a new version to recompute."; // SWP-COPY-22, COPY-727

    // ---- SET: Area 1 Setup & Goal State (Ruling 272, COPY-728..749, LAB-01 clean) ----
    public const string SetupSeedDesign = "Seed design"; // COPY-SET-1, COPY-728
    public static string SetupReseedAs(int nextOrdinal) => $"Re-seed as r{nextOrdinal}"; // COPY-SET-2, COPY-729
    public static string SetupLinkedStatus(string preset) => $"Linked · {preset}"; // COPY-SET-3, COPY-730
    public const string SetupDirectParametric = "Direct parametric"; // COPY-SET-4, COPY-731
    public const string SetupProvenanceLegend = "Stated · Inferred · Defaulted"; // COPY-SET-5, COPY-732
    public static string SetupTargetDeviation(string name, string target, string seeded, double relDelta) =>
        string.Create(CultureInfo.InvariantCulture, $"target {name} {target} · seeded {seeded} · {(relDelta >= 0 ? "+" : "−")}{Math.Abs(relDelta * 100):0.#} %"); // COPY-SET-6, COPY-733
    public static string SetupSectionFallback(string preferred, string reason, string genFallback) =>
        $"Preferred section {preferred} ({reason}) · Using GEN fallback: {genFallback}"; // COPY-SET-7, COPY-734
    public static string SetupAcknowledgeFlagged(int count) => $"Acknowledge {count} flagged assumption(s) to enable Seed"; // COPY-SET-8, COPY-735
    public const string SetupWakefoilMappingNote = "Wakefoil uses the Surf preset with Flagged boat-wake speeds (no public wakefoil dataset)."; // COPY-SET-9, COPY-736
    public static string SetupReseedNotice(int nextBrief, int nextRev) =>
        $"Re-seeding appends Setup brief v{nextBrief} and Design revision r{nextRev}. Earlier revisions r1–r{nextRev - 1} stay in history; existing runs become Historical."; // COPY-SET-10, COPY-737
    public static string SetupSeedReceipt(int rev, string preset, int briefV, int goalV) =>
        $"Seeded r{rev} from {preset} (brief v{briefV}, goal v{goalV})."; // COPY-SET-11, COPY-738
    public static string SetupGoalSavedReceipt(int goalV) => $"Goal state saved as v{goalV}. Geometry is unchanged."; // COPY-SET-12, COPY-739
    public const string SetupEditedByUser = "edited by user"; // COPY-SET-13, COPY-740
    public const string SetupPolarUnavailable = "Unavailable — polar data not computed for this section"; // COPY-SET-14, COPY-741
    public static string SetupGwaFrontAreaWarning(double areaCm2) =>
        string.Create(CultureInfo.InvariantCulture, $"Front wing area {areaCm2:0.#} cm² is below GWA Race minimum 700 cm² (GWA Race Box v2022-02-01, 2022-02-01)."); // COPY-SET-15, COPY-742
    public static string SetupGwaMastLengthWarning(double mastCm) =>
        string.Create(CultureInfo.InvariantCulture, $"Mast length {mastCm:0.#} cm exceeds GWA Race maximum 115 cm (GWA Race Box v2022-02-01, 2022-02-01)."); // COPY-SET-16, COPY-743
    public const string SetupIqfoilCard = "iQFOiL one-design benchmark: 900 cm² front · 255 cm² tail · shim −2°…+1° (iQFOiL 2025)."; // COPY-SET-17, COPY-744
    public const string SetupFormulaKiteCard = "IKA Formula Kite tolerances: span ±2 mm · chord −1 mm · general ±0.4 mm · mass ±4 % (dimensional maxima Flagged)."; // COPY-SET-18, COPY-745
    public const string SetupOpenClassCard = "Open class — no equipment box rules apply."; // COPY-SET-19, COPY-746
    public const string SetupExcludeFinding = "Exclude finding…"; // COPY-SET-20, COPY-747
    public const string SetupExclusionReasonRequired = "Exclusion reason is required."; // COPY-SET-20, COPY-747
    public static string SetupTipClampNotice(string minFormatted) =>
        $"Tip chord is held at the minimum {minFormatted} (max of 5 mm and 2 % of root chord)."; // COPY-SET-21, COPY-748
    public const string SetupWeightsInvalid = "Weights must be finite and non-negative, with at least one weight above 0."; // COPY-SET-22, COPY-749

    // ---- SLV: Area 5 Guided Solver Setup (Ruling 69, spec amendment §5, SETUP-04 copy-lint clean) ----
    public const string SolverNotSetUp = "Solver: not set up";
    public const string SolverReady = "Solver: Ready";
    public const string SolverNotReady = "Solver: not ready";
    public static string SolverSettingUp(int stepNumber, int totalSteps, int? percent) =>
        percent is { } p
            ? $"Solver: step {stepNumber} of {totalSteps} · {p} %"
            : $"Solver: step {stepNumber} of {totalSteps}";
    public static string SolverUnverifiedDisclosure(string solver) =>
        $"This {solver} is not the build CFD Workbench was tested with. Results may differ from tested results. Runs will be marked \"unverified install\".";
    public const string SolverUnsignedAppDisclosure =
        "OpenFOAM.app is signed by its author but not notarised by Apple. CFD Workbench checks it against the tested file before use.";
    public static string SolverReadySentence(string solver, string version, string duration, string time) =>
        $"Ready — {solver} {version} passed its test run on this computer ({duration}, {time}). You can run CFD analyses.";
    public static string SolverNotReadySentence(string cause, string nextStep) =>
        $"Not ready — the test run failed: {cause}. Next step: {nextStep}.";
    public static string SolverStepRefused(string reason) =>
        $"Step refused: outside the allow-list — {reason}";

    // ---- RUN: Area 5 CFD Run Pipeline fixed strings (Wave 10, LAB-01 compliant) ----
    public const string CfdMeshScreenOnly = "mesh screen — not the y+ gate (awaiting stationary field)";
    public const string CfdPayloadFailed = "Unavailable — run payload failed its check";
    public const string CfdNoOutputs = "Solver exited 0 with no required outputs";
    public const string CfdCheckpointInvalid = "Checkpoint could not be validated — use Retry sample for a clean run";
    public const string CfdSu2UnsupportedMultiphase = "SU2 v8.5.0 does not support free-surface or cavitation physics";

    // ---- RES: Area 6 Results, Replay, Difference Flood, Candidate Ladder & ParaView (Wave 10, LAB-01 compliant) ----
    public const string ParaViewNotFound =
        "ParaView 5.12+ not found — surface floods and forces remain; slices, streamlines and isosurfaces need ParaView (BSD-3) · Open in ParaView disabled";
    public const string ParaViewReady =
        "ParaView 5.12+ available — opens case directory in an external process (no VTK library linked)";
    public const string ResultsSeparationUnavailable = "No supported criterion in this sample";
    public const string ResultsReplayBanner = "Parametric sweep — sequence over admitted samples";
    public const string ResultsRangeUnlocked = "Range unlocked — per-sample scale";
    public const string ResultsMeshDiffers = "Unavailable — mesh differs";
    public const string ResultsStreamlinesSteadyRans = "instantaneous integral curves of the mean field (steady RANS)";
    public const string ResultsStreamlinesMovingDash = "affordance, not fluid motion";
    public const string ResultsTurbulentKineticEnergy = "modeled turbulent kinetic energy, m²/s², model, mean-flow basis";

    // ---- AI: Cross-area BYOK Assistants (Wave 11, LAB-01 compliant) ----
    public const string AssistantNoKey =
        "No API key configured — every design, analysis, solver setup, run, results, and export tool works without it.";
    public const string AssistantExportNoAction = "No assistant action here.";
    public const string AssistantUnevaluated = "Unevaluated on this model";
    public const string AssistantNotRecorded = "Not recorded";
    public const string AssistantKnowledgeUnavailable = "Bundled knowledge corpus unavailable (integrity check failed).";
    public const string AssistantRedirectRefused =
        "Endpoint returned an HTTP redirect, which is refused to protect your API key.";
    public static string AssistantDailyCapReached(int used, int cap) =>
        $"Daily UTC request cap reached ({used} of {cap}). Raise the cap in Settings or wait for the next UTC day.";
    public static string AssistantTransportFailed(string errorKind, string detail) =>
        $"Assistant request failed ({errorKind}): {detail}. Manual workflow is unaffected.";

    // ---- CAT-EXP: Expanded section catalog & 1-click user .dat import (COPY-916..923, proposed, LAB-01 clean) ----
    public const string CatalogFamilyHydrofoil = "CFDW Hydrofoil"; // COPY-916
    public const string CatalogImportDatButton = "Import .dat to My sections…"; // COPY-917
    public static string CatalogImportSuccess(string name) =>
        $"Imported “{name}” to My sections. Select Replace to apply it."; // COPY-918
    public const string CatalogImportReadError = "The .dat file couldn't be read. Nothing was saved."; // COPY-919
    public const string CatalogImportCancelled = "Import cancelled. Nothing was saved."; // COPY-920
    public const string CatalogImportInvalidDat = "The file isn't a supported Selig or Lednicer .dat section (max 1 MiB). Nothing was saved."; // COPY-922
    public const string CatalogImportSaveError = "Couldn't save the imported section to My sections. Nothing was saved."; // COPY-923
}
