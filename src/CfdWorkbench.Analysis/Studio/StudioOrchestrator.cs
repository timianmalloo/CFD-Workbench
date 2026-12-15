using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using CfdWorkbench.Analysis.Assistant;
using CfdWorkbench.Core;
using CfdWorkbench.Core.Assistant;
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
    double? TakeoffKnots = null);

/// <summary>The SimReq slots gathered so far from plain English; null is "not said yet".</summary>
public sealed record StudioSimReqDraft(
    string Revision,
    string SurfaceHash,
    FoilReqQty? Speed,
    string? TrimKind,
    FoilReqQty? Trim,
    FoilReqQty? Depth,
    bool DepthUnknown,
    string? WaterKind,
    FoilReqQty? WaterTemp,
    int? RequestedPointCount = null,
    string? RequestedPressureArm = null,
    bool Experiment = false);

/// <summary>One grilling step: the next plain-English question, or the validated SimReq 1.0 text once every slot is filled.</summary>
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
    string? StagedCommand = null);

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

    private static readonly Regex Numeral = new(@"(?<![A-Za-z0-9_.])[-+]?\d+(?:\.\d+)?(?![0-9]|\.[0-9]|D\b)", RegexOptions.CultureInvariant);
    private static readonly Regex OrdinalPrefix = new(@"^\s*$", RegexOptions.CultureInvariant);
    private static readonly Regex InternalParenthetical = new(@"\s*\([^()]*\b[A-Z]{2,}-\d[^()]*\)", RegexOptions.CultureInvariant);

    private static readonly Regex SpeedText = new(@"(\d+(?:\.\d+)?)\s*(kn|kts|knots?|m/s)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex LoadText = new(@"(\d+(?:\.\d+)?)\s*(kg|kilos?|N|newtons?)\b", RegexOptions.CultureInvariant);
    private static readonly Regex AlphaText = new(@"(-?\d+(?:\.\d+)?)\s*(?:deg(?:rees?)?\b(?!\s*C\b)|°(?!\s*C))", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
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
    public static StudioLocalEvaluation EvaluateLocal(StudioLocalRequest request)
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
        var sections = Placement.Sections(request.FoilDslBytes, etas, xs, CancellationToken.None);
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
            assumptions.Add("No water temperature was given, so viscous drag and vapour pressure use 15 C.");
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
            (statedLoadN, statedLoadBasis) = (kg * Gravity, "rider-mass");

        var op = new OperatingPoint(request.SpeedMps, pAtm, depthRef, DisciplinePresets.RootLeadingEdgeDatum, request.AlphaDeg, statedLoadN);
        var solution = wingMethod.Solve(sections, op, water, CancellationToken.None);
        var strips = wingMethod.Couple(request.FoilDslBytes, sections, solution, op, water, CancellationToken.None);
        var sectionTier = SectionTier.Evaluate(request.FoilDslBytes, etas, strips, op, water, CancellationToken.None);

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
        double? totalCd = (cdN2, cdN4) switch
        {
            ({ } a, { } b) => 0.5 * (a + b),
            ({ } a, null) => a,
            (null, { } b) => b,
            _ => null
        };
        double? glideLd = totalCd is { } cdv && cdv > 1e-6 && cl > 0 ? cl / cdv : null;

        double? localCpMin = sectionTier.Cavitation.CpMin;
        double? localVCritKnots = depthRef is not null && sectionTier.Cavitation.CriticalSpeed is { } vcs
            ? vcs / DisciplinePresets.KnotsToMps
            : null;

        double? localTakeoffKnots = null;
        if (statedLoadN is { } takeoffLoad && takeoffLoad > 0)
        {
            const double takeoffAttitudeDeg = 8.0;
            var takeoffOp = new OperatingPoint(request.SpeedMps, pAtm, depthRef, DisciplinePresets.RootLeadingEdgeDatum, takeoffAttitudeDeg, takeoffLoad);
            var takeoffSolution = wingMethod.Solve(sections, takeoffOp, water, CancellationToken.None);
            double takeoffCl = area > 1e-9 && qDyn > 1e-9 ? takeoffSolution.Forces.Sum(f => Loads.Lift(f.Fx, f.Fz, takeoffAttitudeDeg)) / (qDyn * area) : 0.0;
            if (takeoffCl > 0.05)
            {
                double vTakeoffMps = Math.Sqrt(2.0 * takeoffLoad / (water.Rho * area * takeoffCl));
                localTakeoffKnots = vTakeoffMps / DisciplinePresets.KnotsToMps;
                assumptions.Add("Takeoff speed is estimated at an 8.0 deg wing attitude using the 3D vortex lattice lift coefficient.");
            }
        }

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
            TotalCd: totalCd, GlideLd: glideLd, MinCp: localCpMin, VCritKnots: localVCritKnots, TakeoffKnots: localTakeoffKnots);
    }

    private static double? ComputeTotalCd(IReadOnlyList<StripLoad> strips, double inducedDragN, double sRef, double qDyn, bool useNcrit4)
    {
        if (sRef <= 1e-9 || qDyn <= 1e-9 || strips.Count == 0) return null;
        double profileDragN = 0.0;
        int valid = 0;
        foreach (var s in strips)
        {
            double? cdStrip = useNcrit4 ? s.CdNcrit4.Value : s.CdNcrit2.Value;
            if (cdStrip is null || !double.IsFinite(cdStrip.Value)) continue;
            double width = (s.YHigh is { } yh && s.YLow is { } yl) ? Math.Abs(yh - yl) : (sRef / Math.Max(1, strips.Count) / Math.Max(1e-6, s.Chord));
            profileDragN += qDyn * s.Chord * width * cdStrip.Value;
            valid++;
        }
        return valid == 0 ? null : (inducedDragN + profileDragN) / (qDyn * sRef);
    }

    /// <summary>Thin-airfoil zero-lift angle α_L0 = −(1/π)∫(dz/dx)(cos θ − 1) dθ of one section, from its analytic camber slope.</summary>
    private static double ZeroLiftAlphaDeg(SectionSample section)
    {
        double integral = 0;
        for (int i = 1; i < section.X.Count; i++)
        {
            double t0 = Math.Acos(Math.Clamp(1 - 2 * section.X[i - 1], -1, 1));
            double t1 = Math.Acos(Math.Clamp(1 - 2 * section.X[i], -1, 1));
            double f0 = section.CamberSlope[i - 1] * (Math.Cos(t0) - 1);
            double f1 = section.CamberSlope[i] * (Math.Cos(t1) - 1);
            integral += (t1 - t0) * (f0 + f1) / 2;
        }
        return VortexLattice.ToDegrees(-integral / Math.PI);
    }

    // ---------------------------------------------------------------- grilling

    /// <summary>The next FoilReq 2.0 grilling question with plain copy, or null when the brief is settled.</summary>
    public static GrillQuestion? NextFoilReqQuestion(FoilReq2Document doc, IReadOnlyList<GrillResolution> history)
    {
        ArgumentNullException.ThrowIfNull(doc);
        var question = GrillTreeEngine.NextQuestion(doc.ToFoilReq1Document(), history ?? []);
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

    /// <summary>A new FoilReq 2.0 document with the answer applied; the input document and its stiffness block are untouched.</summary>
    public static FoilReq2Document ResolveFoilReqQuestion(FoilReq2Document doc, string questionId, string? optionId, string? customAnswer = null)
    {
        ArgumentNullException.ThrowIfNull(doc);
        var answered = GrillTreeEngine.ResolveQuestion(doc.ToFoilReq1Document(), questionId, optionId, customAnswer);
        return doc with
        {
            Brief = answered.Brief,
            Rider = answered.Rider,
            Water = answered.Water,
            Envelope = answered.Envelope,
            References = answered.References,
            Objectives = answered.Objectives,
            Maneuvers = answered.Maneuvers,
            OpenQuestions = answered.OpenQuestions,
        };
    }

    private static string PlainCopy(string text, string fallback)
    {
        string cleaned = InternalParenthetical.Replace(text, "").Trim();
        if (cleaned.EndsWith(" .", StringComparison.Ordinal)) cleaned = cleaned[..^2] + ".";
        return StudioNarrativeBuilder.IsCopyClean(cleaned, out _) ? cleaned : fallback;
    }

    /// <summary>Opens a SimReq grilling for the accepted revision, carrying optional <c>--points</c>, <c>--arm</c> and <c>--experiment</c> overrides.</summary>
    public static StudioSimReqGrillStep StartSimReqGrill(
        string revision,
        string surfaceHash,
        int? pointCount = null,
        string? pressureArm = null,
        bool experiment = false) =>
        Step(new StudioSimReqDraft(revision, surfaceHash, null, null, null, null, false, null, null, pointCount, pressureArm, experiment));

    /// <summary>The same answers with the typed <c>--experiment</c> flag set: a refused speed above 25 knots is asked again with it.</summary>
    public static StudioSimReqGrillStep WithExperiment(StudioSimReqDraft draft)
    {
        ArgumentNullException.ThrowIfNull(draft);
        return Step(draft with { Experiment = true });
    }

    /// <summary>Folds one plain-English answer into the draft (every slot it names, in any order) and asks for the next missing slot.</summary>
    public static StudioSimReqGrillStep AnswerSimReq(StudioSimReqDraft draft, string text)
    {
        ArgumentNullException.ThrowIfNull(draft);
        text ??= "";
        var next = draft;
        if (SpeedText.Match(text) is { Success: true } speed)
            next = next with { Speed = new FoilReqQty(Number(speed.Groups[1].Value), speed.Groups[2].Value.Equals("m/s", StringComparison.OrdinalIgnoreCase) ? "m/s" : "kn") };
        if (LoadText.Match(text) is { Success: true } load)
            next = next with { TrimKind = "hold_load", Trim = new FoilReqQty(Number(load.Groups[1].Value), load.Groups[2].Value.StartsWith('N') || load.Groups[2].Value.StartsWith('n') ? "N" : "kg") };
        else if (AlphaText.Match(text) is { Success: true } alpha)
            next = next with { TrimKind = "fixed_alpha", Trim = new FoilReqQty(Number(alpha.Groups[1].Value), "deg") };
        if (DepthUnknownText.IsMatch(text)) next = next with { Depth = null, DepthUnknown = true };
        else if ((DepthBefore.Match(text) is { Success: true } d1 ? d1 : DepthAfter.Match(text)) is { Success: true } depth)
        {
            double value = Number(depth.Groups[1].Value);
            double meters = depth.Groups[2].Value.ToLowerInvariant() switch { "cm" => value / 100, "mm" => value / 1000, _ => value };
            next = next with { Depth = new FoilReqQty(Math.Round(meters, 6), "m"), DepthUnknown = false };
        }
        if (SaltText.IsMatch(text)) next = next with { WaterKind = "ittc_seawater" };
        else if (FreshText.IsMatch(text)) next = next with { WaterKind = "ittc_freshwater" };
        if (TempText.Match(text) is { Success: true } temp) next = next with { WaterTemp = new FoilReqQty(Number(temp.Groups[1].Value), "C") };
        return Step(next);
    }

    private static double Number(string token) => double.Parse(token, NumberStyles.Float, CultureInfo.InvariantCulture);

    private static StudioSimReqGrillStep Step(StudioSimReqDraft draft)
    {
        (string Slot, string Question)? missing =
            draft.Speed is null ? ("speed", "What speed should the simulation check? For example: 25 kn.")
            : draft.Trim is null ? ("trim", "Should it hold your riding weight (for example 90 kg) or a fixed angle of attack (for example 4.5 degrees)?")
            : draft.Depth is null && !draft.DepthUnknown ? ("depth", "How deep does the wing ride below the surface? For example 45 cm, or say the depth is unknown.")
            : draft.WaterKind is null || draft.WaterTemp is null ? ("water", "Salt or fresh water, and what temperature? For example: salt water at 15 C.")
            : null;
        if (missing is { } ask) return new StudioSimReqGrillStep(draft, ask.Slot, ask.Question, false, null, null, [], []);

        var stated = new FoilReqTag("@stated");
        var defaulted = new FoilReqTag("@defaulted");
        string trimText = draft.TrimKind == "hold_load" ? "holding " + draft.Trim!.Format() : "at " + draft.Trim!.Format();
        var depthTag = draft.DepthUnknown ? new FoilReqTag("@unknown") : stated;
        int requestedPoints = Math.Clamp(draft.RequestedPointCount ?? 1, 1, 3);
        var points = new List<SimReqScenarioPoint>(requestedPoints)
        {
            new("studio_point", draft.Speed!.Format() + " " + trimText, draft.Speed, stated, draft.TrimKind!, draft.Trim, stated,
                draft.Depth, draft.DepthUnknown, depthTag)
        };
        if (requestedPoints >= 2)
        {
            var carveSpeed = new FoilReqQty(Math.Round(Math.Max(4.0, draft.Speed.Value * 0.72), 1), draft.Speed.Unit);
            points.Add(new("carve_point", carveSpeed.Format() + " " + trimText, carveSpeed, stated, draft.TrimKind!, draft.Trim, stated,
                draft.Depth, draft.DepthUnknown, depthTag));
        }
        if (requestedPoints == 3)
        {
            var highSpeed = new FoilReqQty(Math.Round(Math.Min(55.0, draft.Speed.Value * 1.15), 1), draft.Speed.Unit);
            points.Add(new("high_speed_point", highSpeed.Format() + " " + trimText, highSpeed, stated, draft.TrimKind!, draft.Trim, stated,
                draft.Depth, draft.DepthUnknown, depthTag));
        }

        // D1: a speed Studio does not run is asked again, by name, before there is a setup to confirm. The flag is only staged, never set.
        var knots = points.Select(p => p.Speed.TryToMps(out double mps) ? mps / DisciplinePresets.KnotsToMps : double.NaN).ToArray();
        if (knots.Select(k => StudioSolvePlan.SpeedRefusal(k, draft.Experiment)).FirstOrDefault(r => r is not null) is { } refused)
            return new StudioSimReqGrillStep(draft, "speed", refused, false, null, null, [], [],
                StagedCommand: refused.Contains(StudioSolvePlan.ExperimentCommand, StringComparison.Ordinal) ? StudioSolvePlan.ExperimentCommand : null);
        var notes = StudioSolvePlan.SpeedNotes(knots, draft.Experiment);

        string resolvedArm = draft.RequestedPressureArm is "gpu_petsc4foam" or "cpu_gamg"
            ? draft.RequestedPressureArm
            : "cpu_gamg";
        var armTag = draft.RequestedPressureArm is "gpu_petsc4foam" or "cpu_gamg" ? stated : defaulted;

        // The verification and execution settings the rider was not asked about: tagged @defaulted in the SimReq and listed for the reader.
        var doc = new SimReqDocument(SimReqDocument.CurrentVersion, new SimReqTarget(draft.Revision, draft.SurfaceHash), points,
            new SimReqPhysics(SimReqDocument.SteadyRansSpalartAllmaras, draft.WaterKind!, draft.WaterTemp!, SimReqDocument.SinglePhaseCpScreen),
            new SimReqVerification("structured", defaulted, "standard", defaulted, 1.0, 0.001, 0.0002, 2000),
            new SimReqExecution(resolvedArm, armTag, StudioSolvePlan.SurfaceInterval, StudioSolvePlan.EstimatedMinutesPerPoint * requestedPoints));
        string[] defaults =
        [
            "Mesh: structured, standard density (default).",
            "Wall resolution target: y+ 95th percentile at most 1.0 (default).",
            "Convergence: Cl within 0.001 and Cd within 0.0002, at most 2000 iterations (default).",
            "Solver: 16 processor cores, about two hours for each point, one point after another; a flow picture every 500 iterations (default).", // COPY-1076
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
        StudioLocalEvaluation? localAtFlow = null)
    {
        ArgumentNullException.ThrowIfNull(local);
        var beside = flow is null ? local : SamePoint(localAtFlow, flow) ?? SamePoint(local, flow);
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
            CfdAlphaDeg: flow?.Provenance.AlphaDeg);

        static StudioLocalEvaluation? SamePoint(StudioLocalEvaluation? at, FlowArtifactBundle flow) =>
            at is not null && at.SurfaceHash == flow.Provenance.SurfaceHash && Math.Abs(at.SpeedMps / flow.Provenance.SpeedMps - 1) < 0.002 &&
            Math.Abs(at.AlphaDeg - flow.Provenance.AlphaDeg) < 0.01 ? at : null;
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
            if (value is { } v && double.IsFinite(v)) facts.Add(new StudioGroundedFact(name, v, unit, source));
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
            Add("speed (kn)", local.SpeedMps / DisciplinePresets.KnotsToMps, "kn", source);
            Add("angle of attack", local.AlphaDeg, "deg", source);
            Add("lift coefficient", local.Cl, "", source);
            Add("induced drag coefficient", local.InducedCd, "", source);
            Add("total drag coefficient", local.TotalCd, "", source);
            Add("local lift-to-drag ratio", local.GlideLd, "", source);
            Add("local minimum Cp", local.MinCp, "", source);
            Add("local cavitation inception speed", local.VCritKnots, "kn", source);
            Add("local takeoff speed", local.TakeoffKnots, "kn", source);
            Add("span efficiency", local.SpanEfficiency, "", source);
            Add("lift", local.LiftNewtons, "N", source);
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
            Add("y+ 95th percentile", flow.YPlusP95, "", source);
            Add("3D speed", flow.Provenance.SpeedMps, "m/s", source);
            Add("3D speed (kn)", flow.Provenance.SpeedMps / DisciplinePresets.KnotsToMps, "kn", source);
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
    /// The numerals in <paramref name="prose"/> that no ledger fact supports at the precision written (sign ignored) and that do not
    /// appear in <paramref name="groundedText"/>; a list ordinal at the start of a line is not a quantity.
    /// </summary>
    public static IReadOnlyList<string> FindUngroundedNumerals(string prose, IReadOnlyList<StudioGroundedFact> ledger, string groundedText)
    {
        ArgumentNullException.ThrowIfNull(ledger);
        var groundedTokens = Numeral.Matches(groundedText ?? "").Select(m => m.Value.TrimStart('+', '-')).ToHashSet(StringComparer.Ordinal);
        var ungrounded = new List<string>();
        foreach (Match match in Numeral.Matches(prose ?? ""))
        {
            int lineStart = prose!.LastIndexOf('\n', Math.Max(0, match.Index - 1)) + 1;
            string after = prose[(match.Index + match.Length)..];
            if (OrdinalPrefix.IsMatch(prose[lineStart..match.Index]) && (after.StartsWith(". ", StringComparison.Ordinal) || after.StartsWith(')'))) continue;
            string token = match.Value.TrimStart('+', '-');
            if (groundedTokens.Contains(token)) continue;
            int decimals = token.Contains('.') ? token.Length - token.IndexOf('.') - 1 : 0;
            double value = double.Parse(token, NumberStyles.Float, CultureInfo.InvariantCulture);
            bool supported = ledger.Any(f => Math.Abs(Math.Round(Math.Abs(f.Value), decimals, MidpointRounding.AwayFromZero) - value) < 1e-9);
            if (!supported) ungrounded.Add(match.Value);
        }
        return ungrounded;
    }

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
        var numerals = FindUngroundedNumerals(prose, ledger, grounded.FullPlainText);
        bool clean = StudioNarrativeBuilder.IsCopyClean(prose, out string? violation);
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
        RedactionContext? redaction = null)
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
            "Explain the requested aspect of the active hydrofoil design (quoted in the explain-topic excerpt below) in clear plain English. " +
            "Ground your explanation in the station section profiles, thickness, camber, planform geometry, rider brief, and evaluation facts in the shared context. " +
            "Quote only numbers that appear in the shared context, never invent or convert numbers, and never use superlatives.";

        var resolvedKnowledge = knowledgeIds ?? DefaultKnowledgeIds.Value;
        var topicExcerpts = new[] { new UntrustedExcerpt("explain-topic", "topic-0", report.Topic) };
        var prepared = await guided.PrepareAsync(GuidedAssistantService.Ask(question, shared, resolvedKnowledge, topicExcerpts), redaction, cancellation).ConfigureAwait(false);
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
        bool clean = StudioNarrativeBuilder.IsCopyClean(prose, out string? violation);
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
