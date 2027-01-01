using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using CfdWorkbench.Analysis.Assistant;
using CfdWorkbench.Core;
using CfdWorkbench.Core.Assistant;
using CfdWorkbench.Core.CfdRun;
using CfdWorkbench.Core.Notebook;
using CfdWorkbench.Core.Studio;

namespace CfdWorkbench.Analysis.Studio;

/// <summary>The local (Tier-0/1) evaluation request: the accepted FoilDSL bytes and their revision id, the operating point and water density.</summary>
public sealed record StudioLocalRequest(byte[] FoilDslBytes, string AcceptedId, double SpeedMps, double AlphaDeg, double WaterRhoKgPerM3)
{
    /// <summary>The brief whose stiffness block (if any) is sized; its rider mass is the default sizing load.</summary>
    public FoilReq2Document? FoilReq { get; init; }

    /// <summary>An explicit 1g system load in newtons; overrides the rider mass.</summary>
    public double? TotalLoadNewtons { get; init; }

    /// <summary>Optional riding depth below the free surface in metres; overrides <see cref="FoilReq"/> when set. Leaving depth unset keeps local cavitation speed unavailable.</summary>
    public double? DepthRefMeters { get; init; }

    /// <summary>Optional water temperature in degrees Celsius for ITTC viscosity and vapour pressure.</summary>
    public double? WaterTempC { get; init; }
}

/// <summary>
/// The local evaluation of one accepted revision, bound to its <see cref="SourceHash"/> and <see cref="SurfaceHash"/>. Stiffness
/// numbers are a sizing estimate only: <see cref="SizingDisclosure"/> and <see cref="CouplingDisclosure"/> travel with them
/// (ADR-0017, Ruling 329 D1), and <see cref="Assumptions"/> names every input the brief did not state.
/// </summary>
public sealed record StudioLocalEvaluation(
    string AcceptedId,
    string SourceHash,
    string SurfaceHash,
    double HalfSpanMeters,
    double SpanMeters,
    double AreaSquareMeters,
    double AspectRatio,
    double MidChordSweepDeg,
    double ZeroLiftAlphaDeg,
    double SpeedMps,
    double AlphaDeg,
    double Cl,
    double InducedCd,
    double SpanEfficiency,
    double LiftNewtons,
    StiffnessSizingResult? Stiffness,
    string? StiffnessLoadBasis,
    string? SizingDisclosure,
    string? CouplingDisclosure,
    IReadOnlyList<string> Assumptions,
    double? TotalCd = null,
    double? GlideLd = null,
    double? MinCp = null,
    double? VCritKnots = null,
    double? TakeoffKnots = null)
{
    public double? TotalDragNewtons { get; init; }
    /// <summary>Why there is no total drag and no lift-to-drag ratio; null when both are there.</summary>
    public string? DragNotAssessed { get; init; }
    public double? LoadNewtons { get; init; }
    public WaterRecord? Water { get; init; }
    /// <summary>The point of the local verdict; null for an estimate at a point that somebody else chose, such as that of a 3D run.</summary>
    public StudioVerdictPoint? Point { get; init; }
    /// <summary>What stands beside the verdict; null until it is worked out.</summary>
    public StudioVerdictScreens? Screens { get; init; }
    /// <summary>Why <see cref="Screens"/> will not come for this verdict; null while they are worked out, and when they are there.</summary>
    public string? ScreensNotComputed { get; init; }
    /// <summary>Why the first strip without a section drag has none, and the range of the strips' Reynolds numbers.</summary>
    internal string? MissingDragCode { get; init; }
    internal double LowestReynolds { get; init; }
    internal double HighestReynolds { get; init; }
    /// <summary>The strips of this estimate, for the flagged drag of the same point.</summary>
    internal IReadOnlyList<StripLoad> Strips { get; init; } = [];
    /// <summary>The cavitation number at the governing station, where its lowest pressure stands, and the depth of the estimate.</summary>
    internal double? Sigma { get; init; }
    internal string? LowestPressureAt { get; init; }
    internal double? DepthMeters { get; init; }
}

/// <summary>A stated trim: a fixed angle (<c>fixed_alpha</c>, degrees) or a load the wing holds (<c>hold_load</c>, kg or N).</summary>
public sealed record StudioSimReqTrim(string Kind, FoilReqQty Value);

/// <summary>
/// The SimReq slots gathered so far from plain English; null or empty is "not said yet". <see cref="Speeds"/> are the stated points in
/// order (up to 3); <see cref="Trims"/> is one trim for every point, or one for each point in the same order. Studio makes no point up.
/// </summary>
public sealed record StudioSimReqDraft(
    string Revision,
    string SurfaceHash,
    IReadOnlyList<FoilReqQty> Speeds,
    IReadOnlyList<StudioSimReqTrim> Trims,
    FoilReqQty? Depth,
    bool DepthUnknown,
    string? WaterKind,
    FoilReqQty? WaterTemp,
    int? RequestedPointCount = null,
    string? RequestedPressureArm = null,
    bool Experiment = false);

/// <summary>One grilling step: the next plain-English question, or the validated SimReq 1.0 text once every slot is filled. <see cref="Notes"/>
/// are said before the confirm (D1's call-out and the note below 8 knots); <see cref="StagedCommand"/> is a command Studio offers to put in
/// the command line, never runs; <see cref="AnsweredSlots"/> names the setup slots populated by the turn that produced this step (FR-132).</summary>
public sealed record StudioSimReqGrillStep(
    StudioSimReqDraft Draft,
    string? MissingSlot,
    string? NextQuestion,
    bool Ready,
    string? SimReqText,
    SimReqDocument? Document,
    IReadOnlyList<string> Defaulted,
    IReadOnlyList<SimReqFinding> Findings,
    IReadOnlyList<string>? Notes = null,
    string? StagedCommand = null,
    IReadOnlyList<string>? AnsweredSlots = null);

/// <summary>
/// One ranked candidate as a typed command for Desktop or CLI to run through its own edit path; Analysis never applies it.
/// <see cref="ChangesGeometry"/> is true for commands that would create a new revision.
/// </summary>
public sealed record StudioCandidateProposal(
    int Rank,
    string Title,
    string CommandText,
    StudioSlashCommand Command,
    bool ChangesGeometry,
    string ExpectedGain,
    string TradeOff,
    string Basis);

/// <summary>One measured or computed number the assistant prose may quote (the grounding ledger).</summary>
public sealed record StudioGroundedFact(string Name, double Value, string Unit, string Source);

/// <summary>
/// The narrative a reader sees. <see cref="Mode"/> is <c>offline</c> (no assistant or no key), <c>assistant</c> (prose passed
/// the assistant validators, the ledger numeral check and the copy rules), <c>withheld</c> (prose quoted an ungrounded number or
/// banned copy; the grounded narrative replaces it) or <c>fallback</c> (the call was blocked or failed; the grounded narrative
/// is shown). <see cref="ErrorCode"/> carries the gate, validator or provider code.
/// </summary>
public sealed record StudioNarrativeReply(
    string Text,
    string Mode,
    StudioAssessmentNarrative Grounded,
    IReadOnlyList<string> UngroundedNumerals,
    string? CopyViolation,
    string? ErrorCode,
    long DurationMs);

/// <summary>
/// A prepared narrative call. <see cref="Guided"/> holds the byte-exact payload the host shows for consent
/// (<c>Guided.Call.Payload</c>); <see cref="Final"/> is set instead when no request may be sent (offline, no key, locked model,
/// daily cap), and is the reply to show.
/// </summary>
public sealed record StudioNarrativePrepared(StudioAssessmentNarrative Grounded, string SharedContext, GuidedPrepared? Guided, StudioNarrativeReply? Final);

/// <summary>
/// Grounded reply for <c>/explain [&lt;topic&gt;]</c>. <see cref="Mode"/> is <c>offline</c>, <c>assistant</c>, <c>withheld</c>, or <c>fallback</c>.
/// </summary>
public sealed record StudioExplainReply(
    string Text,
    string Mode,
    StudioExplainReport Grounded,
    IReadOnlyList<string> UngroundedNumerals,
    string? CopyViolation,
    string? ErrorCode,
    long DurationMs);

/// <summary>
/// Prepared <c>AI-04</c> consent-gated <c>ContextualQa</c> call for <c>/explain [&lt;topic&gt;]</c>.
/// </summary>
public sealed record StudioExplainPrepared(
    StudioExplainReport Grounded,
    string SharedContext,
    IReadOnlyList<StudioGroundedFact> Ledger,
    GuidedPrepared? Guided,
    StudioExplainReply? Final);

/// <summary>
/// The end-to-end Studio coordinator in Analysis. It reads the accepted revision (bytes and identity) and never edits it: local
/// hydro plus stiffness sizing, plain-English grilling into FoilReq 2.0 and SimReq 1.0, ranked candidates returned as typed
/// commands, and the BYOK assistant narrative. The narrative goes through the one sanctioned assistant path (the guided
/// service: consent preview, key, model receipt, daily cap, validators, audit), then through numeral grounding against the
/// Studio ledger; any number not in the ledger or the deterministic narrative withholds the prose.
/// </summary>
public sealed class StudioOrchestrator
{
    /// <summary>Ruling 329 D1: the bend–twist coupling behind every twist number is inferred, never measured.</summary>
    public const string CouplingDisclosureText =
        "Twist from bend-twist coupling is an inferred sizing estimate: the coupling strength is scaled from the fibre angle, not measured on a laminate.";

    private const double Gravity = 9.80665;

    private const string NarrativeQuestion =
        "Rewrite the Studio assessment in the shared context as short plain-English riding advice. Quote only numbers that appear in the " +
        "shared context, exactly as written there. Never add, round or convert numbers, and never use superlatives.";

    private static readonly Regex InternalParenthetical = new(@"\s*\([^()]*\b[A-Z]{2,}-\d[^()]*\)", RegexOptions.CultureInvariant);

    // A quantity, or a list of numbers that shares its unit ("15, 20 and 25 kn"): group list holds the leading numbers, last the final one.
    private const string Listed = @"(?<list>(?:-?\d+(?:\.\d+)?\s*(?:,\s*(?:and\s+)?|and\s+|&\s*))*)(?<last>-?\d+(?:\.\d+)?)\s*";
    private static readonly Regex ListedNumber = new(@"-?\d+(?:\.\d+)?", RegexOptions.CultureInvariant);
    private static readonly Regex SpeedText = new(Listed + @"(?<unit>kn|kts|knots?|m/s)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex LoadText = new(Listed + @"(?<unit>kg|kilos?|N|newtons?)\b", RegexOptions.CultureInvariant);
    private static readonly Regex AlphaText = new(Listed + @"(?:deg(?:rees?)?\b(?!\s*C\b)|°(?!\s*C))", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>The most points one setup solves: they run one after another, each for <see cref="SolveTimeEstimate.MinutesPerPoint"/>.</summary>
    public const int MaxPoints = 3;
    private static readonly Regex DepthBefore = new(@"(\d+(?:\.\d+)?)\s*(cm|mm|m)\b(?!/)\s*(?:deep|depth|down|below|under|submerg)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex DepthAfter = new(@"(?:depth|deep|submerg\w*)\D{0,20}?(\d+(?:\.\d+)?)\s*(cm|mm|m)\b(?!/)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex DepthUnknownText = new(@"depth\s+(?:is\s+)?unknown|unknown\s+depth|don'?t\s+know\s+(?:the\s+)?depth|not\s+sure\s+(?:of|about)\s+(?:the\s+)?depth",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex SaltText = new(@"\b(?:salt|sea|ocean)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex FreshText = new(@"\b(?:fresh|lake|river)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex TempText = new(@"(-?\d+(?:\.\d+)?)\s*(?:°\s*C\b|degrees?\s*C\b|celsius\b|C\b)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private readonly GuidedAssistantService? guided;

    /// <summary>The BYOK seam: the host's guided assistant service (null keeps the Studio offline and deterministic).</summary>
    public StudioOrchestrator(GuidedAssistantService? guided = null)
    {
        this.guided = guided;
    }

    // ---------------------------------------------------------------- local evaluation

    /// <summary>
    /// Tier-0/1 local hydrodynamic evaluation via <see cref="ProductWingMethod"/> + <see cref="SectionTier.Evaluate"/> (honoring
    /// full spanwise geometric twist, coupled viscous profile drag, cavitation inception screening when depth is known, and
    /// takeoff speed when load is known) plus Tier-1 coupled-beam stiffness sizing.
    /// </summary>
    public static StudioLocalEvaluation EvaluateLocal(StudioLocalRequest request, CancellationToken cancellation = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(request.FoilDslBytes);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.AcceptedId);
        if (!(double.IsFinite(request.SpeedMps) && request.SpeedMps > 0 && double.IsFinite(request.AlphaDeg)
              && double.IsFinite(request.WaterRhoKgPerM3) && request.WaterRhoKgPerM3 > 0))
            throw new ContractError("STU-LOCAL-INPUT", "The local estimate needs a positive speed and water density.");
        var parsed = FoilSource.Parse(request.FoilDslBytes);
        if (!parsed.IsParsed || parsed.SurfaceHash is null)
            throw new ContractError("STU-LOCAL-INPUT", "The accepted foil does not parse.");

        var assumptions = new List<string>();
        var wingMethod = new ProductWingMethod();
        var settings = wingMethod.Settings;
        var etas = settings.SectionEtas ?? throw new ContractError("STU-LOCAL-INPUT", "Wing station grid is unavailable.");
        var xs = settings.SectionXs ?? throw new ContractError("STU-LOCAL-INPUT", "Section chord grid is unavailable.");
        var sections = Placement.Sections(request.FoilDslBytes, etas, xs, cancellation);
        var reference = wingMethod.Reference(request.FoilDslBytes);

        double span = reference.BRef;
        double halfSpan = span / 2.0;
        double area = reference.SRef;
        double aspect = span * span / area;

        // Compute chord-weighted effective zero-lift angle (including geometric twist) and mid-chord sweep on the sampled loft.
        double loftHalfArea = 0, alphaZeroWeighted = 0;
        for (int i = 1; i < sections.Count; i++)
        {
            double dy = sections[i].Frame.SpanMeters - sections[i - 1].Frame.SpanMeters;
            double strip = dy * (sections[i].Frame.ChordMeters + sections[i - 1].Frame.ChordMeters) / 2.0;
            loftHalfArea += strip;
            double a0Prev = ZeroLiftAlphaDeg(sections[i - 1]) - sections[i - 1].Frame.TwistDegrees;
            double a0Curr = ZeroLiftAlphaDeg(sections[i]) - sections[i].Frame.TwistDegrees;
            alphaZeroWeighted += strip * (a0Prev + a0Curr) / 2.0;
        }
        double MidChord(SectionSample s) => (s.Frame.LeadingMeters + s.Frame.TrailingMeters) / 2.0;
        double spanDelta = sections[^1].Frame.SpanMeters - sections[0].Frame.SpanMeters;
        double sweep = spanDelta > 1e-9 ? VortexLattice.ToDegrees(Math.Atan2(MidChord(sections[^1]) - MidChord(sections[0]), spanDelta)) : 0.0;
        double alphaZero = loftHalfArea > 1e-9 ? alphaZeroWeighted / loftHalfArea : 0.0;

        // Resolve ITTC water properties and riding depth without inventing unstated depth.
        double tempC;
        if (request.WaterTempC is { } reqTemp && double.IsFinite(reqTemp))
            tempC = Math.Clamp(reqTemp, 0.0, 50.0);
        else if (request.FoilReq?.Water.Temp is { } briefTemp && briefTemp.TryToCelsius(out double btc))
            tempC = Math.Clamp(btc, 0.0, 50.0);
        else
        {
            tempC = 15.0;
            assumptions.Add("No water temperature was given, so viscous drag and vapour pressure use 15 °C.");
        }
        double salinity = request.FoilReq?.Water.Kind is { } wk
            ? (string.Equals(wk, "fresh", StringComparison.OrdinalIgnoreCase) ? 0.0 : OperatingPoints.SaltSalinityGPerKg)
            : (request.WaterRhoKgPerM3 < 1010.0 ? 0.0 : OperatingPoints.SaltSalinityGPerKg);
        var baseWater = WaterTable.At(tempC, salinity);
        var water = baseWater with { Rho = request.WaterRhoKgPerM3 };

        double pAtm = request.FoilReq?.Water.PAtm is { } pQty && pQty.TryToPa(out double pa) ? pa : DisciplinePresets.StandardAtmospherePa;
        double? depthRef = null;
        if (request.DepthRefMeters is { } reqDepth && double.IsFinite(reqDepth) && reqDepth > 0)
            depthRef = reqDepth;
        else if (request.FoilReq?.Water is { IsDepthUnset: false, DepthRef: { } dQty } && dQty.TryToMeters(out double dm) && dm > 0)
            depthRef = dm;

        double? statedLoadN = null;
        string? statedLoadBasis = null;
        if (request.TotalLoadNewtons is { } explicitLoad)
            (statedLoadN, statedLoadBasis) = (explicitLoad, "explicit");
        else if (request.FoilReq?.Rider.Find("mass")?.Quantity is { } mass && mass.TryToKg(out double kg))
        {
            var kit = request.FoilReq.Rider.Find("kit") ?? request.FoilReq.Rider.Find("foil_mass");
            double gear = kit != null && kit.Quantity.TryToKg(out double kgKit) ? kgKit : 0;
            (statedLoadN, statedLoadBasis) = ((kg + gear) * Gravity, gear > 0 ? "rider-and-gear" : "rider-mass");
        }

        var op = new OperatingPoint(request.SpeedMps, pAtm, depthRef, DisciplinePresets.RootLeadingEdgeDatum, request.AlphaDeg, statedLoadN);
        var solution = wingMethod.Solve(sections, op, water, cancellation);
        var strips = wingMethod.Couple(request.FoilDslBytes, sections, solution, op, water, cancellation);
        var sectionTier = SectionTier.Evaluate(request.FoilDslBytes, etas, strips, op, water, cancellation);

        double qDyn = 0.5 * water.Rho * request.SpeedMps * request.SpeedMps;
        double lift = strips.Sum(s => Loads.Lift(s.Fx, s.Fz, request.AlphaDeg));   // the strips' forces are in the wing's axes
        double cl = area > 1e-9 && qDyn > 1e-9 ? lift / (qDyn * area) : 0.0;
        double inducedDragN = Loads.InducedDrag(strips, water.Rho, s => s.YHigh - s.YLow ?? 0).Value
            ?? throw new ContractError("STU-LOCAL-INPUT", "The lattice gave no induced drag.");
        double inducedCd = area > 1e-9 && qDyn > 1e-9 ? inducedDragN / (qDyn * area) : 0.0;
        double spanEfficiency = inducedCd > 1e-9 && aspect > 1e-9 && Math.Abs(cl) > 1e-9
            ? (cl * cl) / (Math.PI * aspect * inducedCd)
            : 0.0;

        double? cdN2 = ComputeTotalCd(strips, inducedDragN, area, qDyn, useNcrit4: false);
        double? cdN4 = ComputeTotalCd(strips, inducedDragN, area, qDyn, useNcrit4: true);
        double? totalCd = 0.5 * (cdN2 + cdN4);
        string? dragNotAssessed = totalCd is not null ? null : Labels.DragNotAssessed(strips);
        double? glideLd = totalCd is { } cdv && cdv > 1e-6 && cl > 0 ? cl / cdv : null;

        double? localCpMin = sectionTier.Cavitation.CpMin;
        double? localVCritKnots = depthRef is not null && sectionTier.Cavitation.CriticalSpeed is { } vcs
            ? vcs / DisciplinePresets.KnotsToMps
            : null;

        StiffnessSizingResult? stiffness = null;
        string? basis = null;
        if (request.FoilReq?.Stiffness is { } block)
        {
            double load;
            if (statedLoadN is { } sl && statedLoadBasis is { } sb) (load, basis) = (sl, sb);
            else
            {
                (load, basis) = (lift, "local-lift");
                assumptions.Add("No rider mass was given, so the stiffness sizing carries the local lift at the chosen speed.");
            }
            double bias = 0;
            if (block.FiberBiasDeg is { } fiber) bias = fiber.Value;
            else assumptions.Add("No fibre angle was given, so the sizing uses fibres along the span.");
            var spec = new StiffnessSpecInput(block.Construction, block.Laminate, bias, load);
            if (block.SkinThickness is { } skin && skin.TryToMeters(out double skinMeters)) spec = spec with { SkinThicknessMeters = skinMeters };
            else if (block.Construction == StiffnessConstructions.SkinOverCore)
                assumptions.Add(string.Create(CultureInfo.InvariantCulture, $"No skin thickness was given, so the sizing uses {spec.SkinThicknessMeters * 1000:0.0} mm."));
            stiffness = StiffnessSizingEngine.Evaluate(request.FoilDslBytes, spec);
        }

        return new StudioLocalEvaluation(request.AcceptedId, parsed.SourceHash, parsed.SurfaceHash, halfSpan, span, area, aspect, sweep, alphaZero,
            request.SpeedMps, request.AlphaDeg, cl, inducedCd, spanEfficiency, lift, stiffness, basis,
            stiffness is null ? null : stiffness.Disclosure, stiffness is null ? null : CouplingDisclosureText, assumptions,
            TotalCd: totalCd, GlideLd: glideLd, MinCp: localCpMin, VCritKnots: localVCritKnots)
        {
            TotalDragNewtons = totalCd * qDyn * area,
            DragNotAssessed = dragNotAssessed,
            LoadNewtons = statedLoadN,
            Water = water,
            MissingDragCode = strips.SelectMany(s => new[] { s.CdNcrit2, s.CdNcrit4 }).FirstOrDefault(v => v.Value is null)?.UnavailableReason,
            LowestReynolds = strips.Count == 0 ? 0 : strips.Min(s => s.ReLocal),
            HighestReynolds = strips.Count == 0 ? 0 : strips.Max(s => s.ReLocal),
            Strips = strips,
            Sigma = depthRef is null ? null : sectionTier.Cavitation.Sigma,
            LowestPressureAt = StudioVerdictWords.Place(sectionTier),
            DepthMeters = depthRef
        };
    }

    /// <summary>Fast preview for a revision without a recorded sweep. The wing estimator supplies induced drag only.</summary>
    public static SweepChartData EstimateCurve(StudioLocalEvaluation local, UnitPreferences units, double? selectedAlpha)
    {
        var water = local.Water ?? DisciplinePresets.DefaultSaltWater15C;
        double[] alphas = [0, 2, 4, 6];
        var rows = new List<SweepCaseRow>();
        foreach (double alpha in alphas)
        {
            var output = WingEstimator.Outputs(local.AspectRatio, local.MidChordSweepDeg, alpha - local.ZeroLiftAlphaDeg);
            foreach (int knots in new[] { 10, 14, 18, 22 })
            {
                double speed = knots * DisciplinePresets.KnotsToMps;
                double qS = 0.5 * water.Rho * speed * speed * local.AreaSquareMeters;
                var conditions = OperatingPoints.Derive(OperatingPoints.Custom(speed, alpha, null), water, local.AreaSquareMeters / local.SpanMeters);
                rows.Add(new SweepCaseRow(rows.Count, $"estimate-{rows.Count}", "Estimate", speed, null, alpha, null,
                    SweepAttemptState.Completed, 1, null, null, null, null, false, SweepCaseFreshness.Current, "Current",
                    conditions, output.Cl, output.Cdi, null, null, null, null, null, null, "Induced drag only",
                    output.E, output.Cl * qS, output.Cdi * qS, null, null, "Local estimate"));
            }
        }
        return SweepProjection.BuildLiftAndDragChart(rows, SweepXAxis.Speed, units, true, alphas, selectedAlpha,
            null, "Local estimate · induced drag only");
    }

    /// <summary>The point and the water that a local estimate was made for.</summary>
    public static string LocalPoint(StudioLocalEvaluation local)
    {
        ArgumentNullException.ThrowIfNull(local);
        return string.Create(CultureInfo.InvariantCulture, $"{local.SpeedMps / DisciplinePresets.KnotsToMps:0.0} kn, {local.AlphaDeg:+0.0;-0.0;0.0}°") + // COPY-1956
            (local.Water is { } water ? string.Create(CultureInfo.InvariantCulture, $", {water.TemperatureC:0.#} °C water") : "");
    }

    /// <summary>The wing's drag coefficient, or null when any strip has no section drag: a sum over the rest reads too low.</summary>
    private static double? ComputeTotalCd(IReadOnlyList<StripLoad> strips, double inducedDragN, double sRef, double qDyn, bool useNcrit4)
    {
        if (sRef <= 1e-9 || qDyn <= 1e-9 || strips.Count == 0) return null;
        double profileDragN = 0.0;
        foreach (var s in strips)
        {
            double? cdStrip = useNcrit4 ? s.CdNcrit4.Value : s.CdNcrit2.Value;
            if (cdStrip is null || !double.IsFinite(cdStrip.Value)) return null;
            double width = (s.YHigh is { } yh && s.YLow is { } yl) ? Math.Abs(yh - yl) : (sRef / Math.Max(1, strips.Count) / Math.Max(1e-6, s.Chord));
            profileDragN += qDyn * s.Chord * width * cdStrip.Value;
        }
        return (inducedDragN + profileDragN) / (qDyn * sRef);
    }

    /// <summary>Thin-airfoil zero-lift angle α_L0 = −(1/π)∫(dz/dx)(cos θ − 1) dθ of one section, from its analytic camber slope.</summary>
    private static double ZeroLiftAlphaDeg(SectionSample section)
    {
        double integral = 0;
        for (int i = 1; i < section.X.Count; i++)
        {
            double t0 = Math.Acos(Math.Clamp(1 - 2 * section.X[i - 1], -1, 1));
            double t1 = Math.Acos(Math.Clamp(1 - 2 * section.X[i], -1, 1));
            // A round nose has a vertical tangent. Its weighted contribution tends to zero at x/c = 0.
            double f0 = t0 == 0 ? 0 : section.CamberSlope[i - 1] * (Math.Cos(t0) - 1);
            double f1 = section.CamberSlope[i] * (Math.Cos(t1) - 1);
            integral += (t1 - t0) * (f0 + f1) / 2;
        }
        return VortexLattice.ToDegrees(-integral / Math.PI);
    }

    // ---------------------------------------------------------------- grilling

    /// <summary>The next FoilReq 2.0 grilling question with plain copy (including stiffness tension per FR-131), or null when the brief is settled.</summary>
    public static GrillQuestion? NextFoilReqQuestion(FoilReq2Document doc, IReadOnlyList<GrillResolution> history)
    {
        ArgumentNullException.ThrowIfNull(doc);
        var question = GrillTreeEngine.NextQuestion(doc, history ?? []);
        if (question is null) return null;
        return question with
        {
            Prompt = PlainCopy(question.Prompt, question.Category),
            Options = question.Options.Select((o, i) => o with
            {
                Label = PlainCopy(o.Label, "Option " + (i + 1).ToString(CultureInfo.InvariantCulture)),
                ImpactPreview = PlainCopy(o.ImpactPreview, ""),
            }).ToArray(),
        };
    }

    /// <summary>A new FoilReq 2.0 document with the answer applied; the input document is untouched.</summary>
    public static FoilReq2Document ResolveFoilReqQuestion(FoilReq2Document doc, string questionId, string? optionId, string? customAnswer = null)
    {
        ArgumentNullException.ThrowIfNull(doc);
        return GrillTreeEngine.ResolveQuestion(doc, questionId, optionId, customAnswer);
    }

    /// <summary>A new FoilReq 2.0 document with a grill question skipped and recorded as <c>@skipped</c> (flagged).</summary>
    public static FoilReq2Document SkipFoilReqQuestion(FoilReq2Document doc, string questionId)
    {
        ArgumentNullException.ThrowIfNull(doc);
        return GrillTreeEngine.SkipQuestion(doc, questionId);
    }

    /// <summary>A new FoilReq 2.0 document with an answered question open again (UX-STU-3 revise); the stiffness block is untouched.</summary>
    public static FoilReq2Document ReopenFoilReqQuestion(FoilReq2Document doc, string questionId)
    {
        ArgumentNullException.ThrowIfNull(doc);
        return GrillTreeEngine.ReopenQuestion(doc, questionId);
    }

    private static string PlainCopy(string text, string fallback)
    {
        string cleaned = InternalParenthetical.Replace(text, "").Trim();
        if (cleaned.EndsWith(" .", StringComparison.Ordinal)) cleaned = cleaned[..^2] + ".";
        return StudioNarrativeBuilder.IsCopyClean(cleaned, out _) ? cleaned : fallback;
    }

    /// <summary>Opens a SimReq grilling for the accepted revision, carrying optional <c>--points</c> (a count or stated points), <c>--arm</c>
    /// and <c>--experiment</c> overrides.</summary>
    public static StudioSimReqGrillStep StartSimReqGrill(
        string revision,
        string surfaceHash,
        int? pointCount = null,
        string? pressureArm = null,
        bool experiment = false,
        IReadOnlyList<StudioSolvePointSpec>? points = null) =>
        Step(new StudioSimReqDraft(revision, surfaceHash, points?.Select(p => p.Speed).ToArray() ?? [],
            points?.Select(p => new StudioSimReqTrim(p.TrimKind, p.Trim)).ToArray() ?? [], null, false, null, null, pointCount, pressureArm, experiment));

    /// <summary>The same answers with the typed <c>--experiment</c> flag set: a refused speed above 25 knots is asked again with it.</summary>
    public static StudioSimReqGrillStep WithExperiment(StudioSimReqDraft draft)
    {
        ArgumentNullException.ThrowIfNull(draft);
        return Step(draft with { Experiment = true });
    }

    /// <summary>The simulation-setup slots recognized in <paramref name="text"/>, in canonical order (<c>speed</c>, <c>trim</c>, <c>depth</c>, <c>water</c>).</summary>
    public static IReadOnlyList<string> DetectSimReqSlots(string? text)
    {
        text ??= "";
        var slots = new List<string>(4);
        if (Stated(SpeedText, text).Any()) slots.Add("speed");
        if (Stated(LoadText, text).Any() || Stated(AlphaText, text).Any()) slots.Add("trim");
        if (DepthUnknownText.IsMatch(text) || DepthBefore.IsMatch(text) || DepthAfter.IsMatch(text)) slots.Add("depth");
        if (SaltText.IsMatch(text) || FreshText.IsMatch(text) || TempText.IsMatch(text)) slots.Add("water");
        return slots;
    }

    /// <summary>Reconstructs a <see cref="StudioSimReqDraft"/> from a persisted <see cref="SimReqDocument"/> so a saved setup can be revised (FR-132).</summary>
    public static StudioSimReqDraft DraftFromSimReq(SimReqDocument doc, bool experiment = false)
    {
        ArgumentNullException.ThrowIfNull(doc);
        var speeds = doc.Scenarios.Select(p => p.Speed).ToArray();
        var trims = doc.Scenarios.Select(p => new StudioSimReqTrim(p.TrimKind, p.TrimValue)).ToArray();
        if (trims.Length > 1 && trims.All(t => t == trims[0]))
            trims = [trims[0]];
        var first = doc.Scenarios.FirstOrDefault();
        return new StudioSimReqDraft(
            doc.Target.Revision,
            doc.Target.SurfaceHash,
            speeds,
            trims,
            first?.DepthRef,
            first?.DepthExplicitUnknown ?? false,
            doc.Physics.WaterKind,
            doc.Physics.WaterTemp,
            RequestedPointCount: speeds.Length > 1 ? speeds.Length : null,
            RequestedPressureArm: doc.Execution.PressureArmTag.Kind == "@stated" ? doc.Execution.PressureArm : null,
            Experiment: experiment);
    }

    /// <summary>
    /// FR-132 (Ruling 350 A(d)): clears only the named simulation-setup slots (<c>speed</c>, <c>trim</c>, <c>depth</c>, <c>water</c>)
    /// while keeping all other answered slots intact, returning the reopened grilling step.
    /// </summary>
    public static StudioSimReqGrillStep ReopenSimReqSlots(StudioSimReqDraft draft, IReadOnlyList<string> slots)
    {
        ArgumentNullException.ThrowIfNull(draft);
        ArgumentNullException.ThrowIfNull(slots);
        var next = draft;
        foreach (string slot in slots)
        {
            switch (slot)
            {
                case "speed":
                    next = next with { Speeds = [] };
                    break;
                case "trim":
                    next = next with { Trims = [] };
                    break;
                case "depth":
                    next = next with { Depth = null, DepthUnknown = false };
                    break;
                case "water":
                    next = next with { WaterKind = null, WaterTemp = null };
                    break;
            }
        }
        return Step(next);
    }

    /// <summary>Folds one plain-English answer into the draft (every slot it names, in any order) and asks for the next missing slot.</summary>
    public static StudioSimReqGrillStep AnswerSimReq(StudioSimReqDraft draft, string text)
    {
        ArgumentNullException.ThrowIfNull(draft);
        text ??= "";
        var next = draft;
        var answeredSlots = new List<string>(4);
        var speeds = Stated(SpeedText, text).Select(m => (m.Index, Value: new FoilReqQty(m.Value, m.Unit.Equals("m/s", StringComparison.OrdinalIgnoreCase) ? "m/s" : "kn"))).ToArray();
        // A reply to "which other speeds" adds to the stated ones, and so does a speed stated when three are full (Ruling 336: it is asked
        // about, never dropped); any other speed answer restates them.
        if (speeds.Length > 0)
        {
            answeredSlots.Add("speed");
            next = next with { Speeds = draft.Speeds.Count > 0 && (draft.Speeds.Count < NeededPoints(draft) || draft.Speeds.Count == MaxPoints) ? [.. draft.Speeds, .. speeds.Select(s => s.Value)] : speeds.Select(s => s.Value).ToArray() };
        }
        var trims = Stated(LoadText, text).Select(m => (m.Index, Trim: new StudioSimReqTrim("hold_load", new FoilReqQty(m.Value, m.Unit.StartsWith('N') || m.Unit.StartsWith('n') ? "N" : "kg"))))
            .Concat(Stated(AlphaText, text).Select(m => (m.Index, Trim: new StudioSimReqTrim("fixed_alpha", new FoilReqQty(m.Value, "deg")))))
            .OrderBy(t => t.Index).Select(t => t.Trim).ToArray();
        if (trims.Length > 0)
        {
            answeredSlots.Add("trim");
            next = next with { Trims = trims };
        }
        if (DepthUnknownText.IsMatch(text))
        {
            answeredSlots.Add("depth");
            next = next with { Depth = null, DepthUnknown = true };
        }
        else if ((DepthBefore.Match(text) is { Success: true } d1 ? d1 : DepthAfter.Match(text)) is { Success: true } depth)
        {
            answeredSlots.Add("depth");
            double value = Number(depth.Groups[1].Value);
            double meters = depth.Groups[2].Value.ToLowerInvariant() switch { "cm" => value / 100, "mm" => value / 1000, _ => value };
            next = next with { Depth = new FoilReqQty(Math.Round(meters, 6), "m"), DepthUnknown = false };
        }
        bool waterTouched = false;
        if (SaltText.IsMatch(text)) { next = next with { WaterKind = "ittc_seawater" }; waterTouched = true; }
        else if (FreshText.IsMatch(text)) { next = next with { WaterKind = "ittc_freshwater" }; waterTouched = true; }
        if (TempText.Match(text) is { Success: true } temp) { next = next with { WaterTemp = new FoilReqQty(Number(temp.Groups[1].Value), "C") }; waterTouched = true; }
        if (waterTouched) answeredSlots.Add("water");
        return Step(next) with { AnsweredSlots = answeredSlots };
    }

    private static double Number(string token) => double.Parse(token, NumberStyles.Float, CultureInfo.InvariantCulture);

    /// <summary>Every quantity <paramref name="pattern"/> finds, a list such as "15, 20 and 25 kn" as one each, in the order written.</summary>
    private static IEnumerable<(int Index, double Value, string Unit)> Stated(Regex pattern, string text) =>
        pattern.Matches(text).SelectMany(m => ListedNumber.Matches(m.Groups["list"].Value).Select(n => (m.Index + n.Index, Number(n.Value), m.Groups["unit"].Value))
            .Append((m.Groups["last"].Index, Number(m.Groups["last"].Value), m.Groups["unit"].Value)));

    /// <summary>The points the setup has: the stated speeds, or the <c>--points</c> count when more were asked for than stated.</summary>
    private static int NeededPoints(StudioSimReqDraft draft) => Math.Max(draft.RequestedPointCount ?? 1, draft.Speeds.Count);

    private static StudioSimReqGrillStep Step(StudioSimReqDraft draft)
    {
        int needed = NeededPoints(draft);
        (string Slot, string Question)? missing =
            draft.Speeds.Count == 0 && needed == 1 ? ("speed", "What speed should the simulation check? For example: 25 kn.")
            : draft.Speeds.Count == 0 ? ("speed", string.Create(CultureInfo.InvariantCulture, $"What {needed} speeds should the simulation check? For example: 15, 20 and 25 kn.")) // COPY-1110
            : draft.Speeds.Count > MaxPoints ? ("speed", "Studio solves up to 3 points in one setup. Which 3 speeds should it check?") // COPY-1111
            : draft.Speeds.Count < needed ? ("speed", string.Create(CultureInfo.InvariantCulture,
                $"Which {needed - draft.Speeds.Count} more speed{(needed - draft.Speeds.Count == 1 ? "" : "s")} should it check, beside {string.Join(" and ", draft.Speeds.Select(s => s.Format()))}?")) // COPY-1112
            : draft.Trims.Count == 0 ? ("trim", "Should it hold your riding weight (for example 90 kg) or a fixed angle of attack (for example 4.5 degrees)?")
            : draft.Trims.Count != 1 && draft.Trims.Count != draft.Speeds.Count ? ("trim", string.Create(CultureInfo.InvariantCulture,
                $"Give one angle or load for all {draft.Speeds.Count} points, or one for each, in the same order. For example: at 3 degrees.")) // COPY-1113
            : draft.Depth is null && !draft.DepthUnknown ? ("depth", "How deep does the wing ride below the surface? For example 45 cm, or say the depth is unknown.")
            : draft.WaterKind is null || draft.WaterTemp is null ? ("water", "Salt or fresh water, and what temperature? For example: salt water at 15 °C.")
            : null;
        if (missing is { } ask) return new StudioSimReqGrillStep(draft, ask.Slot, ask.Question, false, null, null, [], []);

        var stated = new FoilReqTag("@stated");
        var defaulted = new FoilReqTag("@defaulted");
        var depthTag = draft.DepthUnknown ? new FoilReqTag("@unknown") : stated;
        // Only the stated points: the first keeps the id a one-point setup always had.
        var points = draft.Speeds.Select((speed, i) =>
        {
            var trim = draft.Trims.Count == 1 ? draft.Trims[0] : draft.Trims[i];
            string trimText = trim.Kind == "hold_load" ? "holding " + trim.Value.Format() : "at " + trim.Value.Format();
            return new SimReqScenarioPoint(i == 0 ? "studio_point" : string.Create(CultureInfo.InvariantCulture, $"studio_point_{i + 1}"),
                speed.Format() + " " + trimText, speed, stated, trim.Kind, trim.Value, stated, draft.Depth, draft.DepthUnknown, depthTag);
        }).ToList();
        int requestedPoints = points.Count;

        // D1: a speed Studio does not run is asked again, by name, before there is a setup to confirm. The flag is only staged, never set.
        // A speed too fast for the mesh in the stated water is asked again here too, before the setup is ready (Ruling 342).
        var knots = points.Select(p => p.Speed.TryToMps(out double mps) ? mps / DisciplinePresets.KnotsToMps : double.NaN).ToArray();
        var water = StudioSolvePlan.TryWater(draft.WaterKind, draft.WaterTemp);
        if (StudioSolvePlan.FirstSpeedRefusal(draft.Speeds, draft.Trims, draft.Experiment, water) is { } refused)
            return new StudioSimReqGrillStep(draft, "speed", refused, false, null, null, [], [],
                StagedCommand: refused.Contains(StudioSolvePlan.ExperimentCommand, StringComparison.Ordinal) ? StudioSolvePlan.ExperimentCommand : null);
        var notes = StudioSolvePlan.SpeedNotes(knots, draft.Experiment);

        string resolvedArm = draft.RequestedPressureArm is "gpu_petsc4foam" or "cpu_gamg"
            ? draft.RequestedPressureArm
            : "cpu_gamg";
        var armTag = draft.RequestedPressureArm is "gpu_petsc4foam" or "cpu_gamg" ? stated : defaulted;

        var wallTreatment = water is not null && points.Any(p => p.Speed.TryToMps(out double mps) &&
            StructuredWingMesh.RequiresSpaldingWallLaw(mps, water.Nu, StudioSolvePlan.RefusalAlphaDeg(p.TrimKind, p.TrimValue.Value)))
            ? WallTreatmentKind.SpaldingAllYPlus
            : WallTreatmentKind.WallResolved;
        double yPlusP95Max = wallTreatment == WallTreatmentKind.SpaldingAllYPlus
            ? MeshGateEvaluator.SpaldingYPlusP95Limit : MeshGateEvaluator.WallResolvedYPlusP95Limit;

        // The verification and execution settings the rider was not asked about: tagged @defaulted in the SimReq and listed for the reader.
        var doc = new SimReqDocument(SimReqDocument.CurrentVersion, new SimReqTarget(draft.Revision, draft.SurfaceHash), points,
            new SimReqPhysics(SimReqDocument.SteadyRansSpalartAllmaras, draft.WaterKind!, draft.WaterTemp!, SimReqDocument.SinglePhaseCpScreen),
            new SimReqVerification("structured", defaulted, "standard", defaulted, yPlusP95Max, 0.001, 0.0002, 2000),
            new SimReqExecution(resolvedArm, armTag, StudioSolvePlan.SurfaceInterval, StudioSolvePlan.EstimatedMinutesPerPoint * requestedPoints));
        string[] defaults =
        [
            "Mesh: structured, standard density (default).",
            string.Create(CultureInfo.InvariantCulture, $"Wall resolution target: y+ 95th percentile at most {yPlusP95Max:0.0}, {WallTreatmentText.Of(wallTreatment)} (default)."),
            "Convergence: Cl within 0.001 and Cd within 0.0002, at most 2000 iterations (default).",
            $"Solver: 16 processor cores, {SolveTimeEstimate.Words} for each point, one point after another; a flow picture every 500 iterations (default).", // COPY-1076
        ];
        string text = SimReqSerializer.Format(doc);
        var reparsed = SimReqParser.Parse(text);
        if (!reparsed.IsValid || reparsed.Document is null)
            return new StudioSimReqGrillStep(draft, null, null, false, text, null, defaults,
                [new SimReqFinding(reparsed.ErrorCode ?? SimReqParser.SyntaxErrorCode, "error", "simreq", reparsed.ErrorMessage ?? "The simulation request did not parse.")]);
        var validation = SimReqValidator.Validate(reparsed.Document, draft.SurfaceHash);
        return new StudioSimReqGrillStep(draft, null, null, !validation.HasBlockingError, text, reparsed.Document, defaults, validation.Findings, notes);
    }

    // ---------------------------------------------------------------- narrative inputs and candidates

    /// <summary>The narrative builder's inputs from the local evaluation and (optionally) a 3D flow result, side by side and never averaged.</summary>
    /// <param name="localAtFlow">The local estimate at the flow's own point (<see cref="EvaluateAt"/>). A 3D result is compared with no other:
    /// between two speeds or angles the difference is mostly the change of point.</param>
    public static StudioNarrativeInput BuildNarrativeInput(StudioLocalEvaluation local, FlowArtifactBundle? flow, FoilReq2Document? foilReq, string revisionLabel,
        StudioLocalEvaluation? localAtFlow = null, UnitPreferences? units = null)
    {
        ArgumentNullException.ThrowIfNull(local);
        var beside = flow is null ? local : SamePoint(localAtFlow, flow) ?? (SameWater(local, flow.Provenance) ? SamePoint(local, flow) : null);
        // A wing's inception speed is for the angle it was solved at. Only a run at the ceiling speed says whether the wing reaches it.
        double? ceiling = StudioNarrativeBuilder.CavitationTargetKnots(foilReq);
        bool atCeiling = flow is not null && (ceiling is null || Math.Abs(flow.Provenance.SpeedMps / DisciplinePresets.KnotsToMps - ceiling.Value) <= 0.5);
        var reversed = flow?.SurfaceSamples.Where(s => FlowArtifactExtractor.IsReversed(s, flow.Cl)).ToList() ?? [];
        double? glide = flow is { Cl: { } cl, Cd: { } cd } && cd > 0 ? cl / cd : null;
        return new StudioNarrativeInput(foilReq, revisionLabel, local.SpanMeters, local.AreaSquareMeters, local.AspectRatio,
            LocalGlideLd: beside?.GlideLd,
            CfdGlideLd: glide,
            LocalVCritKnots: atCeiling ? beside?.VCritKnots : local.VCritKnots,
            CfdVCritKnots: atCeiling ? flow!.MinVCritKnots : null,
            LocalTakeoffKnots: local.TakeoffKnots,
            TipDeflectionPercentSemispan1g: local.Stiffness?.OneG.TipDeflectionPercentSemispan,
            TipTwistWashoutDeg1g: local.Stiffness?.OneG.TipTwistDeg,
            HasShearReversal: flow?.HasShearReversal ?? false,
            ShearReversalEtaStart: reversed.Count > 0 ? reversed.Min(s => s.Eta) : null,
            ShearReversalEtaEnd: reversed.Count > 0 ? reversed.Max(s => s.Eta) : null,
            HotspotPins: flow?.HotspotPins,
            CfdSpeedKnots: flow?.Provenance.SpeedMps / DisciplinePresets.KnotsToMps,
            CfdAlphaDeg: flow?.Provenance.AlphaDeg,
            LocalPoint: beside is null ? null : LocalPoint(beside),
            LocalDragNotAssessed: beside?.DragNotAssessed,
            LocalWords: StudioVerdictWords.Of(local, units));

        static StudioLocalEvaluation? SamePoint(StudioLocalEvaluation? at, FlowArtifactBundle flow) =>
            at is not null && at.SurfaceHash == flow.Provenance.SurfaceHash && Math.Abs(at.SpeedMps / flow.Provenance.SpeedMps - 1) < 0.002 &&
            Math.Abs(at.AlphaDeg - flow.Provenance.AlphaDeg) < 0.01 ? at : null;

        // The estimate at the flow's own point took the water and the depth from it. The verdict has those of the brief, so it is asked.
        static bool SameWater(StudioLocalEvaluation at, FlowArtifactProvenance flow) =>
            at.Water is { } water && Math.Abs(water.Rho / flow.WaterRhoKgPerM3 - 1) < 1e-4 && Math.Abs(water.Pv / flow.WaterPvPa - 1) < 0.002 &&
            (at.DepthMeters is { } depth && flow.DepthRefMeters is { } solved ? Math.Abs(depth - solved) < 0.001 : at.DepthMeters is null && flow.DepthRefMeters is null);
    }

    /// <summary>The local estimate of a foil at the speed, angle, depth and water a 3D result was solved at.</summary>
    public static StudioLocalEvaluation EvaluateAt(byte[] foilDslBytes, FlowArtifactProvenance at)
    {
        ArgumentNullException.ThrowIfNull(at);
        // The result keeps its water's density and vapour pressure. The vapour pressure rises with the temperature, so it gives that back.
        double salinity = at.WaterRhoKgPerM3 < 1010.0 ? 0.0 : OperatingPoints.SaltSalinityGPerKg, cold = 0, warm = 50;
        for (int i = 0; i < 40; i++)
        {
            double middle = (cold + warm) / 2;
            if (WaterTable.At(middle, salinity).Pv < at.WaterPvPa) cold = middle; else warm = middle;
        }
        return EvaluateLocal(new StudioLocalRequest(foilDslBytes, at.AcceptedId, at.SpeedMps, at.AlphaDeg, at.WaterRhoKgPerM3)
            { DepthRefMeters = at.DepthRefMeters, WaterTempC = cold });
    }

    /// <summary>The narrative's ranked next steps as typed slash commands (unparseable steps are dropped, ranks renumbered).</summary>
    public static IReadOnlyList<StudioCandidateProposal> ProposeCandidates(StudioAssessmentNarrative narrative)
    {
        ArgumentNullException.ThrowIfNull(narrative);
        var list = new List<StudioCandidateProposal>();
        foreach (var action in narrative.ProposedNextActions.OrderBy(a => a.Rank))
        {
            var parsed = StudioSlashCommandParser.Parse(action.Command);
            if (!parsed.IsValid || parsed.Command is null) continue;
            bool geometry = parsed.Command is StudioSlashCommand.Edit or StudioSlashCommand.Tweak or StudioSlashCommand.Seed;
            list.Add(new StudioCandidateProposal(list.Count + 1, action.Title, action.Command, parsed.Command, geometry, action.ExpectedGain, action.TradeOff, action.Basis));
        }
        return list;
    }

    // ---------------------------------------------------------------- grounding

    /// <summary>Every number the Studio measured or computed for this revision, in the units a reader may see.</summary>
    public static IReadOnlyList<StudioGroundedFact> BuildLedger(StudioLocalEvaluation? local, FlowArtifactBundle? flow, StudioProofState? proof)
    {
        var facts = new List<StudioGroundedFact>();
        void Add(string name, double? value, string unit, string source)
        {
            if (value is not double v || !double.IsFinite(v)) return;
            facts.Add(new StudioGroundedFact(name, v, unit, source));
            if (unit == "N")
            {
                facts.Add(new(name + " (kg)", v * Labels.KilogramsForcePerNewton, "kg", source));
                facts.Add(new(name + " (lb)", v * Labels.LbfPerNewton, "lb", source));
            }
            if (unit == "m/s") facts.Add(new(name + " (kn)", v / DisciplinePresets.KnotsToMps, "kn", source));
            if (unit == "kn") facts.Add(new(name + " (m/s)", v * DisciplinePresets.KnotsToMps, "m/s", source));
        }
        if (local is not null)
        {
            const string source = "local estimate";
            Add("span", local.SpanMeters, "m", source);
            Add("span (mm)", local.SpanMeters * 1000, "mm", source);
            Add("half span", local.HalfSpanMeters, "m", source);
            Add("area", local.AreaSquareMeters, "m2", source);
            Add("area (cm2)", local.AreaSquareMeters * 1e4, "cm2", source);
            Add("aspect ratio", local.AspectRatio, "", source);
            Add("mid-chord sweep", local.MidChordSweepDeg, "deg", source);
            Add("zero-lift angle", local.ZeroLiftAlphaDeg, "deg", source);
            Add("speed", local.SpeedMps, "m/s", source);
            Add("angle of attack", local.AlphaDeg, "deg", source);
            Add("lift coefficient", local.Cl, "", source);
            Add("induced drag coefficient", local.InducedCd, "", source);
            Add("total drag coefficient", local.TotalCd, "", source);
            Add("local lift-to-drag ratio", local.GlideLd, "", source);
            Add("local minimum Cp", local.MinCp, "", source);
            Add("local cavitation inception speed", local.VCritKnots, "kn", source);
            Add("local lowest speed", local.TakeoffKnots, "kn", source);
            Add("span efficiency", local.SpanEfficiency, "", source);
            Add("lift", local.LiftNewtons, "N", source);
            Add("drag", local.TotalDragNewtons, "N", source);
            Add("load", local.LoadNewtons, "N", source);
            Add("water temperature", local.Water?.TemperatureC, "°C", source);
            if (local.Point is { } point)
            {
                Add("speed (stated)", point.SpeedKn, "kn", source);
                Add("cruise band, low end", point.BandMinKn, "kn", source);
                Add("cruise band, high end", point.BandMaxKn, "kn", source);
                foreach (var (name, range) in new[] { ("stated range", point.Stated.Range), ("stated cruise", point.Stated.Cruise) })
                {
                    Add(name + ", low end", range?.LowKn, "kn", source);
                    Add(name + ", high end", range?.HighKn, "kn", source);
                }
                Add("stated speed without a drag", point.PassedOver?.SpeedKn, "kn", source);
                Add("lowest speed the method can assess", point.Span?.LowKn, "kn", source);
                Add("highest speed the method can assess", point.Span?.HighKn, "kn", source);
                Add("rider", point.Load?.RiderKg, "kg", source);
                Add("gear", point.Load?.GearKg, "kg", source);
            }
            foreach (var flagged in local.Screens?.Flagged ?? [])
                if (flagged.Drag is WingSpeedDrag.Flagged { Drag: var drag })
                {
                    string at = string.Create(CultureInfo.InvariantCulture, $"drag at {flagged.SpeedKn:0.##} kn, {StudioNarrativeBuilder.FlaggedWords}");
                    Add(at + " (more disturbed inflow)", drag.DragNcrit2N, "N", source);
                    Add(at + " (less disturbed inflow)", drag.DragNcrit4N, "N", source);
                }
            if (local.Screens?.Governing is { } pressure)
            {
                Add("part of the pressure available that is used", pressure.UsedPercent, "%", source);
                Add("speed of the pressure screen", pressure.SpeedKn, "kn", source);
                Add("depth of the pressure screen", local.Screens.DepthMeters, "m", source);
            }
            if (local.Stiffness is { } st)
            {
                const string sizing = "stiffness sizing estimate";
                foreach (var loadCase in new[] { st.OneG, st.TwoG })
                {
                    string g = loadCase.LoadFactor.ToString("0", CultureInfo.InvariantCulture) + "g";
                    Add("load factor " + g, loadCase.LoadFactor, "g", sizing);
                    Add("tip deflection " + g, loadCase.TipDeflectionMeters, "m", sizing);
                    Add("tip deflection " + g + " (mm)", loadCase.TipDeflectionMeters * 1000, "mm", sizing);
                    Add("tip deflection " + g + " (% semispan)", loadCase.TipDeflectionPercentSemispan, "%", sizing);
                    Add("tip twist " + g, loadCase.TipTwistDeg, "deg", sizing);
                }
                Add("root thickness ratio (%)", st.RootThicknessRatio * 100, "%", sizing);
            }
        }
        if (flow is not null)
        {
            const string source = "3D simulation";
            Add("3D lift coefficient", flow.Cl, "", source);
            Add("3D drag coefficient", flow.Cd, "", source);
            Add("3D lift-to-drag ratio", flow is { Cl: { } cl, Cd: { } cd } && cd > 0 ? cl / cd : null, "", source);
            Add("minimum Cp", flow.MinCp, "", source);
            Add("minimum inception speed", flow.MinVCritKnots, "kn", source);
            Add($"y+ 95th percentile ({WallTreatmentText.Of(flow.WallTreatment)})", flow.YPlusP95, "", source);
            Add("3D speed", flow.Provenance.SpeedMps, "m/s", source);
            Add("3D angle of attack", flow.Provenance.AlphaDeg, "deg", source);
            Add("reference depth", flow.Provenance.DepthRefMeters, "m", source);
            foreach (var pin in flow.HotspotPins)
            {
                Add(pin.Title, pin.Value, pin.Unit, source);
                Add(pin.Title + " span", pin.Eta, "", source);
                Add(pin.Title + " chord (%)", pin.XOverC * 100, "%", source);
            }
        }
        if (proof is not null)
        {
            Add("proof gates settled", proof.Gates.Count(g => g.Status == StudioProofStatus.Met), "", "proof gates");
            Add("proof gates", proof.Gates.Count, "", "proof gates");
        }
        return facts;
    }

    /// <summary>
    /// The numerals in <paramref name="prose"/> that no ledger fact supports at the precision written, sign and all, and that do not
    /// appear in <paramref name="groundedText"/>. The list marks of that text and the words of <paramref name="counts"/> support nothing: they are
    /// positions and counts, no values.
    /// </summary>
    public static IReadOnlyList<string> FindUngroundedNumerals(string prose, IReadOnlyList<StudioGroundedFact> ledger, string groundedText, StudioTargetCounts? counts = null)
    {
        ArgumentNullException.ThrowIfNull(ledger);
        string grounded = AssistantValidators.WithoutListMarks(groundedText ?? "");
        // A space stays where the words of a count stood: the texts on both sides must not become one new number.
        if (counts is not null) grounded = grounded.Replace(counts.MetWords, " ", StringComparison.Ordinal).Replace(counts.GapWords, " ", StringComparison.Ordinal);
        var groundedTokens = AssistantValidators.NumbersIn(grounded).ToHashSet(StringComparer.Ordinal);
        var names = AssistantValidators.NamesIn(grounded).Concat(ledger.SelectMany(f => AssistantValidators.NamesIn(f.Name + " " + f.Unit))).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return AssistantValidators.UnsupportedNumbers(prose, names, Supported);

        bool Supported(string token)
        {
            if (groundedTokens.Contains(token)) return true;
            // An exponent is supported as it is written only: its digits do not say how precisely the value was rounded.
            if (token.Contains('e', StringComparison.OrdinalIgnoreCase)) return false;
            int decimals = token.Contains('.') ? token.Length - token.IndexOf('.') - 1 : 0;
            double value = double.Parse(token, NumberStyles.Float, CultureInfo.InvariantCulture);
            return ledger.Any(f => Math.Abs(Math.Round(f.Value, Math.Min(decimals, 15), MidpointRounding.AwayFromZero) - value) < 1e-9);
        }
    }

    /// <summary>
    /// What is wrong with a drag above the checked range in <paramref name="prose"/>; null when nothing is. Its number needs
    /// <see cref="StudioNarrativeBuilder.FlaggedWords"/> in its own sentence, and no word there or in the sentences beside it that claims a
    /// check. A number that happens to equal such a drag is refused too: the local text then stands, which is always right.
    /// </summary>
    public static string? FlaggedWithoutWords(string prose, IReadOnlyList<StudioGroundedFact> ledger)
    {
        ArgumentNullException.ThrowIfNull(ledger);
        // The view shows a force in the unit of the setting, and the ledger holds newtons.
        double[] values = [.. ledger.Where(f => f.Name.Contains(StudioNarrativeBuilder.FlaggedWords, StringComparison.Ordinal))
            .SelectMany(f => new[] { f.Value, f.Value / GoalStateVersion.StandardGravity, Labels.Force(f.Value, Units.Imperial) })];
        if (values.Length == 0 || string.IsNullOrWhiteSpace(prose)) return null;
        string[] sentences = [.. SentenceEndRegex.Split(prose).Where(s => !string.IsNullOrWhiteSpace(s))];
        for (int i = 0; i < sentences.Length; i++)
        {
            if (!ForceNumberRegex.Matches(sentences[i]).Any(m => IsFlagged(m.Value))) continue;
            if (!sentences[i].Contains(StudioNarrativeBuilder.FlaggedWords, StringComparison.OrdinalIgnoreCase)) return $"a drag that is {StudioNarrativeBuilder.FlaggedWords} stands without these words";
            string around = string.Join(" ", sentences[Math.Max(0, i - 1)..Math.Min(sentences.Length, i + 2)]).Replace(StudioNarrativeBuilder.FlaggedWords, "", StringComparison.OrdinalIgnoreCase);
            if (ClaimedCheckRegex.Match(around) is { Success: true } claim) return $"\"{claim.Value}\" beside a drag that is {StudioNarrativeBuilder.FlaggedWords}";
        }
        return null;

        bool IsFlagged(string token)
        {
            int decimals = token.Contains('.') ? token.Length - token.IndexOf('.') - 1 : 0;
            return double.TryParse(token, NumberStyles.AllowDecimalPoint | NumberStyles.AllowThousands, CultureInfo.InvariantCulture, out double value)
                && values.Any(v => Math.Abs(Math.Round(v, Math.Min(decimals, 15), MidpointRounding.AwayFromZero) - value) < 1e-9);
        }
    }

    private static readonly Regex SentenceEndRegex = new(@"(?<=[.!?])\s+|[\r\n]+", RegexOptions.CultureInvariant);
    // A number that is no force by its own unit, or that names the inflow, is not taken for a drag.
    private static readonly Regex ForceNumberRegex = new(@"(?<![\w.,])(?<!Ncrit\s*)\d+(?:,\d{3})*(?:\.\d+)?(?![\w.,]*\d)(?!\s*(?:kn\b|knots?\b|°|deg|%|percent|mm\b|cm|m\b|km/h|mph|ft\b))", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);
    private static readonly Regex ClaimedCheckRegex = new(@"\b(?:confirm|validat|verif|check|prove[ns]?\b|proof|measur|certif|reliabl|accurate)\w*", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

    private static readonly Lazy<IReadOnlySet<string>> DefaultKnowledgeIds = new(() =>
        new HashSet<string>(KnowledgeRetriever.LoadEmbedded().Entries.Select(e => e.Id), StringComparer.Ordinal));

    private static readonly Regex WithheldNumeralRegex = new(@"numeral\s+'([^']+)'", RegexOptions.CultureInvariant);

    /// <summary>
    /// Builds the grounded narrative and, when an assistant is configured, prepares one consent-gated call that sends nothing:
    /// the host shows <c>Guided.Call.Payload</c> and calls <see cref="SendNarrativeAsync"/> with the consented payload hash. When no
    /// request may go out, <see cref="StudioNarrativePrepared.Final"/> is the grounded reply.
    /// </summary>
    public async Task<StudioNarrativePrepared> PrepareNarrativeAsync(StudioNarrativeInput input, IReadOnlyList<StudioGroundedFact> ledger,
        IReadOnlySet<string>? knowledgeIds = null, CancellationToken cancellation = default, RedactionContext? redaction = null)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(ledger);
        var clock = Stopwatch.StartNew();
        var grounded = StudioNarrativeBuilder.BuildNarrative(input);
        var context = new StringBuilder();
        foreach (var fact in ledger)
            context.Append(fact.Name).Append(' ').Append(fact.Value.ToString("G6", CultureInfo.InvariantCulture))
                   .Append(fact.Unit.Length > 0 ? " " + fact.Unit : "").Append(" (").Append(fact.Source).Append(")\n");
        context.Append('\n').Append(grounded.FullPlainText);
        string shared = context.ToString();
        if (guided is null)
            return new StudioNarrativePrepared(grounded, shared, null, Reply(grounded, grounded.FullPlainText, "offline", clock));
        var resolvedKnowledge = knowledgeIds ?? DefaultKnowledgeIds.Value;
        var prepared = await guided.PrepareAsync(GuidedAssistantService.Ask(NarrativeQuestion, shared, resolvedKnowledge), redaction, cancellation).ConfigureAwait(false);
        if (prepared.Blocked is { } blocked)
        {
            string mode = blocked.State == GuidedCallState.NoKey ? "offline" : "fallback";
            return new StudioNarrativePrepared(grounded, shared, prepared, Reply(grounded, grounded.FullPlainText, mode, clock, error: blocked.Code));
        }
        return new StudioNarrativePrepared(grounded, shared, prepared, null);
    }

    /// <summary>
    /// Sends the consented call (exactly one request) and shows its prose only when the assistant validators showed it and every
    /// numeral is in the Studio ledger or the grounded narrative and the copy is clean; otherwise the grounded narrative.
    /// </summary>
    public async Task<StudioNarrativeReply> SendNarrativeAsync(StudioNarrativePrepared prepared, string consentedPayloadSha256,
        IReadOnlyList<StudioGroundedFact> ledger, CancellationToken cancellation = default)
    {
        ArgumentNullException.ThrowIfNull(prepared);
        ArgumentNullException.ThrowIfNull(ledger);
        if (prepared.Final is { } final) return final;
        if (guided is null || prepared.Guided is null) throw new InvalidOperationException("A narrative call without an assistant was not prepared by this orchestrator.");
        var clock = Stopwatch.StartNew();
        var grounded = prepared.Grounded;
        var outcome = await guided.SendAsync(prepared.Guided, consentedPayloadSha256, cancellation).ConfigureAwait(false);
        if (outcome.State == GuidedCallState.Withheld)
        {
            string? reason = outcome.Validation?.Reason ?? outcome.Code;
            string message = outcome.Validation?.Message ?? "";
            IReadOnlyList<string> withheldNumerals = reason == "unsupported-numeral" && WithheldNumeralRegex.Match(message) is { Success: true } m
                ? [m.Groups[1].Value]
                : [];
            string? copyViolation = reason == "lab01-forbidden-claim" ? message : null;
            return Reply(grounded, grounded.FullPlainText, "withheld", clock, withheldNumerals, copyViolation, reason);
        }
        if (outcome.State != GuidedCallState.Shown || outcome.Validation?.ContextualQa?.Text is not { } text || string.IsNullOrWhiteSpace(text))
            return Reply(grounded, grounded.FullPlainText, "fallback", clock, error: outcome.Code ?? outcome.State.ToString());

        string prose = text.Trim();
        var numerals = FindUngroundedNumerals(prose, ledger, grounded.FullPlainText, grounded.Counts);
        bool clean = StudioNarrativeBuilder.IsCopyClean(prose, out string? violation) && (violation = FlaggedWithoutWords(prose, ledger)) is null;
        return numerals.Count > 0 || !clean
            ? Reply(grounded, grounded.FullPlainText, "withheld", clock, numerals, clean ? null : violation)
            : Reply(grounded, prose, "assistant", clock);
    }

    private static StudioNarrativeReply Reply(StudioAssessmentNarrative grounded, string text, string mode, Stopwatch clock,
        IReadOnlyList<string>? numerals = null, string? violation = null, string? error = null) =>
        new(text, mode, grounded, numerals ?? [], violation, error, clock.ElapsedMilliseconds);

    /// <summary>
    /// Builds the merged grounding ledger for <c>/explain</c>, uniting station section facts (<c>eta</c>, chord, <c>t/c</c>, camber,
    /// twist, tip corner radii, physical root beam depth) with local hydro/stiffness and 3D CFD facts.
    /// </summary>
    public static IReadOnlyList<StudioGroundedFact> BuildExplainLedger(
        StudioExplainReport report,
        StudioLocalEvaluation? localEval = null,
        FlowArtifactBundle? flow = null,
        StudioProofState? proof = null)
    {
        ArgumentNullException.ThrowIfNull(report);
        var combined = new List<StudioGroundedFact>(report.Facts.Count + 32);
        foreach (var f in report.Facts)
            combined.Add(new StudioGroundedFact(f.Name, f.Value, f.Unit, f.Source));
        if (localEval is not null || flow is not null || proof is not null)
            combined.AddRange(BuildLedger(localEval, flow, proof));
        return combined;
    }

    /// <summary>
    /// Prepares one <c>AI-04</c> consent-gated <c>ContextualQa</c> request for <c>/explain</c> without transmitting any network bytes.
    /// </summary>
    public async Task<StudioExplainPrepared> PrepareExplainAsync(
        StudioExplainReport report,
        IReadOnlyList<StudioGroundedFact> ledger,
        IReadOnlySet<string>? knowledgeIds = null,
        CancellationToken cancellation = default,
        RedactionContext? redaction = null,
        string? rawUserQuestion = null)
    {
        ArgumentNullException.ThrowIfNull(report);
        ArgumentNullException.ThrowIfNull(ledger);
        var clock = Stopwatch.StartNew();

        var context = new StringBuilder();
        foreach (var fact in ledger)
        {
            context.Append(fact.Name).Append(' ')
                   .Append(fact.Value.ToString("G6", CultureInfo.InvariantCulture))
                   .Append(fact.Unit.Length > 0 ? " " + fact.Unit : "")
                   .Append(" (").Append(fact.Source).Append(")\n");
        }
        context.Append('\n').Append(report.ExplanationText);
        string shared = context.ToString();

        if (guided is null)
            return new StudioExplainPrepared(report, shared, ledger, null, ExplainReply(report, report.ExplanationText, "offline", clock));

        const string question =
            "Answer the designer's exact question and explain the requested aspect of the active hydrofoil design (quoted in the excerpts below) in clear plain English. " +
            "Ground your explanation in the station section profiles, thickness, camber, planform geometry, rider brief, and evaluation facts in the shared context. " +
            "Quote only numbers that appear in the shared context, never invent or convert numbers, and never use superlatives.";

        var resolvedKnowledge = knowledgeIds ?? DefaultKnowledgeIds.Value;
        var excerpts = new List<UntrustedExcerpt> { new("explain-topic", "topic-0", report.Topic) };
        if (!string.IsNullOrWhiteSpace(rawUserQuestion) &&
            !string.Equals(rawUserQuestion.Trim(), report.Topic.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            excerpts.Add(new UntrustedExcerpt("user-question", "question-0", rawUserQuestion.Trim()));
        }
        var prepared = await guided.PrepareAsync(GuidedAssistantService.Ask(question, shared, resolvedKnowledge, excerpts), redaction, cancellation).ConfigureAwait(false);
        if (prepared.Blocked is { } blocked)
        {
            string mode = blocked.State == GuidedCallState.NoKey ? "offline" : "fallback";
            return new StudioExplainPrepared(report, shared, ledger, prepared, ExplainReply(report, report.ExplanationText, mode, clock, error: blocked.Code));
        }

        return new StudioExplainPrepared(report, shared, ledger, prepared, null);
    }

    /// <summary>
    /// Sends the consented <c>/explain</c> <c>ContextualQa</c> call (1 HTTP request) and enforces numeral grounding, <c>LAB-01</c>
    /// copy hygiene, and Ruling 329 D1 stiffness disclosure.
    /// </summary>
    public async Task<StudioExplainReply> SendExplainAsync(
        StudioExplainPrepared prepared,
        string consentedPayloadSha256,
        CancellationToken cancellation = default)
    {
        ArgumentNullException.ThrowIfNull(prepared);
        if (prepared.Final is { } final)
            return final;
        if (guided is null || prepared.Guided is null)
            throw new InvalidOperationException("An explain call without an assistant was not prepared by this orchestrator.");

        var clock = Stopwatch.StartNew();
        var report = prepared.Grounded;
        var outcome = await guided.SendAsync(prepared.Guided, consentedPayloadSha256, cancellation).ConfigureAwait(false);
        if (outcome.State == GuidedCallState.Withheld)
        {
            string? reason = outcome.Validation?.Reason ?? outcome.Code;
            string message = outcome.Validation?.Message ?? "";
            IReadOnlyList<string> withheldNumerals = reason == "unsupported-numeral" && WithheldNumeralRegex.Match(message) is { Success: true } m
                ? [m.Groups[1].Value]
                : [];
            string? copyViolation = reason == "lab01-forbidden-claim" ? message : null;
            return ExplainReply(report, report.ExplanationText, "withheld", clock, withheldNumerals, copyViolation, reason);
        }
        if (outcome.State != GuidedCallState.Shown || outcome.Validation?.ContextualQa?.Text is not { } text || string.IsNullOrWhiteSpace(text))
            return ExplainReply(report, report.ExplanationText, "fallback", clock, error: outcome.Code ?? outcome.State.ToString());

        string prose = text.Trim();
        if ((report.Focus == StudioExplainFocus.Stiffness ||
             prose.Contains("deflection", StringComparison.OrdinalIgnoreCase) ||
             prose.Contains("stiffness", StringComparison.OrdinalIgnoreCase)) &&
            !prose.Contains("structural sign-off", StringComparison.OrdinalIgnoreCase))
        {
            prose = prose + "\n" + StudioNarrativeBuilder.SizingOnlyDisclosureText;
        }

        var numerals = FindUngroundedNumerals(prose, prepared.Ledger, report.ExplanationText);
        bool clean = StudioNarrativeBuilder.IsCopyClean(prose, out string? violation) && (violation = FlaggedWithoutWords(prose, prepared.Ledger)) is null;
        return numerals.Count > 0 || !clean
            ? ExplainReply(report, report.ExplanationText, "withheld", clock, numerals, clean ? null : violation)
            : ExplainReply(report, prose, "assistant", clock);
    }

    private static StudioExplainReply ExplainReply(
        StudioExplainReport grounded,
        string text,
        string mode,
        Stopwatch clock,
        IReadOnlyList<string>? numerals = null,
        string? violation = null,
        string? error = null) =>
        new(text, mode, grounded, numerals ?? [], violation, error, clock.ElapsedMilliseconds);
}
