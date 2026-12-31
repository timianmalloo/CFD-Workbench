namespace CfdWorkbench.Core;

/// <summary>A stable refusal at a document contract boundary.</summary>
public sealed class ContractError : Exception
{
    public ContractError(string code) : base(code) => Code = code;
    public ContractError(string code, string reason) : base(reason)
    {
        Code = code;
        Reason = reason;
    }
    public ContractError(string code, int line) : base($"{code} at line {line}")
    {
        Code = code;
        Line = line;
    }
    public string Code { get; }
    public string? Reason { get; }
    public int? Line { get; }
}

internal static class Guard
{
    internal static void Require(bool condition, string code)
    {
        if (!condition) throw new ContractError(code);
    }
}

/// <summary>Authored facts only. Availability does not grant geometry or edit authority.</summary>
public sealed record AuthoredBinding(string SourceHash, string State, string? AcceptedId, string? DesignId,
    string? SurfaceHash, string? Evaluator, string? BaseAcceptedId, string? DraftId, long? Generation);
public sealed record AuthoredControl(string Id, double Eta, double OrdinateSi, ExactRatio ExactOrdinateSi,
    bool Editable, IReadOnlyList<string> ApplicableLocks);
public sealed record AuthoredRail(string Name, string SourceUnit, IReadOnlyList<AuthoredControl> Controls);
public sealed record AuthoredAssignment(double Eta, double SpanMeters, string ProfileName, string ProfileIdentity);
public sealed record AuthoredConstraint(string Kind, string Channel, string? VertexId, double? Eta, IReadOnlyList<double> Values);
public sealed record AuthoredAssertion(string Metric, string Comparison, double ValueSi, string? DeclaredUnit, double? ToleranceSi);
public sealed class AuthoredProjection
{
    internal AuthoredProjection(AuthoredBinding binding, string? name, string? unit, double? halfSpan,
        IEnumerable<AuthoredRail> rails, IEnumerable<AuthoredAssignment> assignments, IEnumerable<AuthoredConstraint> constraints, IEnumerable<Diagnostic> diagnostics,
        IEnumerable<AuthoredAssertion>? assertions = null, string tip = "open", double? tipCapRatio = null)
    {
        Binding = binding; Name = name; SourceUnit = unit; HalfSpanMeters = halfSpan;
        Rails = Array.AsReadOnly(rails.Select(rail => rail with { Controls = Array.AsReadOnly(rail.Controls.Select(control => control with
            { ApplicableLocks = Array.AsReadOnly(control.ApplicableLocks.ToArray()) }).ToArray()) }).ToArray());
        Assignments = Array.AsReadOnly(assignments.ToArray());
        Constraints = Array.AsReadOnly(constraints.Select(item => item with { Values = Array.AsReadOnly(item.Values.ToArray()) }).ToArray());
        Diagnostics = Array.AsReadOnly(diagnostics.ToArray());
        Assertions = Array.AsReadOnly((assertions ?? []).ToArray());
        Tip = tip;
        TipCapRatio = tipCapRatio;
    }
    public AuthoredBinding Binding { get; }
    public string? Name { get; }
    public string? SourceUnit { get; }
    public string? DisplayUnit => SourceUnit;
    public double? HalfSpanMeters { get; }
    public string Tip { get; }
    public double? TipCapRatio { get; }
    public IReadOnlyList<AuthoredRail> Rails { get; }
    public IReadOnlyList<AuthoredAssignment> Assignments { get; }
    public IReadOnlyList<AuthoredConstraint> Constraints { get; }
    public IReadOnlyList<Diagnostic> Diagnostics { get; }
    public IReadOnlyList<AuthoredAssertion> Assertions { get; }
    internal AuthoredProjection Rebind(AuthoredBinding binding) => new(binding, Name, SourceUnit, HalfSpanMeters, Rails, Assignments, Constraints, Diagnostics, Assertions, Tip, TipCapRatio);
}

/// <summary>Structured outcome of a FoilDSL 4.2 tip edit (<c>SetTipTangent</c>, <c>SetTipRadius</c>, <c>SetTipCap</c>).
/// Refusals carry <see cref="Code"/>, <see cref="Reason"/>, and optional <see cref="LimitMeters"/> so callers map directly onto UI repair links.</summary>
public sealed record TipEditOutcome(bool Committed, string? AcceptedId, string? Code = null, string? Reason = null,
    double? LimitMeters = null, double? RadiusMeters = null);

/// <summary>
/// Read-only tip-corner facts of one FoilDSL revision: the Tip group rows of docs/specs/rounded-wing-tips.md B1
/// (RTIP2-COPY-02/07/12). Lengths are metres. <see cref="Shape"/> is <c>sharp</c>, <c>radius</c> (Rounded corners) or
/// <c>round</c> (Round tip). The radii are the ones in effect, derived under Round tip. A max radius is the largest that
/// fits with the other corner as stored, truncated to 0.01 mm (0 when none fits). A blend length is the tip edge that
/// blend uses, from the corner point to the blend's end (0 when that corner is sharp). Every derived value is null when
/// the stored corners do not fit the planform, never a plausible wrong number.
/// </summary>
public sealed record TipCornerState(string Shape, double? LeadingRadiusMeters, double? TrailingRadiusMeters,
    double LeadingMaxRadiusMeters, double TrailingMaxRadiusMeters, double? LeadingBlendMeters, double? TrailingBlendMeters,
    double CornerChordMeters, double? FlatTipEdgeMeters, double MinimumMeters)
{
    /// <summary>The facts of <paramref name="source"/> (accepted or draft bytes); null when it is not a parsed foil.</summary>
    public static TipCornerState? Of(byte[] source)
    {
        ArgumentNullException.ThrowIfNull(source);
        var parsed = FoilSource.Parse(source);
        return parsed.IsParsed && parsed.Definition is { Kind: "foil" } definition ? From(definition) : null;
    }

    internal static TipCornerState From(Definition definition)
    {
        var corners = definition.Corners;
        EffectivePlanform? plan;
        try { plan = TipCornerMath.Effective(definition); }
        catch (ContractError) { plan = null; }
        double? Radius(string rail) => corners.Round ? plan?.Blend(rail)?.RadiusMeters : corners.For(rail);
        double? Blend(string rail) => plan is null ? null : plan.Blend(rail)?.FootprintMeters ?? 0;
        return new(corners.Round ? "round" : corners.IsSharp ? "sharp" : "radius", Radius("leading"), Radius("trailing"),
            TipCornerMath.MaxRadiusMeters(definition, "leading"), TipCornerMath.MaxRadiusMeters(definition, "trailing"),
            Blend("leading"), Blend("trailing"), TipCornerMath.CornerChordMeters(definition), plan?.FlatTipEdgeMeters,
            TipChord.MinimumMeters(TipCornerMath.RootChordMeters(definition)));
    }
}

/// <summary>Zero-PII telemetry payload for <c>tip.edit</c> events (docs/design/rounded-wing-tips.md §7).</summary>
public sealed record TipEditTelemetry(string Kind, string? Rail, string Outcome, string Code, double DurationMs);

/// <summary>Zero-PII telemetry payload for <c>geometry.positive_chord</c> events (docs/design/rounded-wing-tips.md §7).</summary>
public sealed record PositiveChordTelemetry(bool FastPath, int Splits, int MaxDepth, string Outcome);

/// <summary>Zero-PII telemetry payload for <c>export.tipcap</c> events (docs/design/rounded-wing-tips.md §7).</summary>
public sealed record TipCapExportTelemetry(string Format, string TipKind, bool OpenTe, int ThetaSteps, double DeviationMm, double DurationMs);
public sealed record AcceptedInspection(AuthoredProjection Authored, GeometryAssessment Geometry)
{
    /// <summary>Derived compatible-fit blend matches for the accepted revision (session memory only; never stored).</summary>
    public IReadOnlyList<BlendMatch> Matches { get; init; } = [];
}

/// <summary>Section editing scope: edit the shared profile, or copy it for one assignment.</summary>
public enum SectionScope { Shared, Independent }
public sealed record BlendInterval(double EtaStart, double EtaEnd, double RootDistanceStartMeters, double RootDistanceEndMeters);
public sealed record ScopeImpact(string Profile, SectionScope Scope, IReadOnlyList<int> AffectedAssignments, IReadOnlyList<BlendInterval> Intervals);
/// <summary>One profile control vertex in normalized chord coordinates. Side is "upper" or "lower".</summary>
public sealed record ProfileVertex(string Side, string Id, double X, double Y, bool Fixed);
public sealed record ProfilePoint(double X, double Y);
/// <summary>A read-only projection of one profile for display and editing; the source stays the only authority.</summary>
public sealed record ProfileView(string Name, string Identity, IReadOnlyList<ProfileVertex> Upper, IReadOnlyList<ProfileVertex> Lower,
    IReadOnlyList<ProfilePoint> UpperCurve, IReadOnlyList<ProfilePoint> LowerCurve, string Closure);

/// <summary>Shape report for one profile construction. MaxDeviation is the maximum |Δy| over 2001 chord samples, both sides. Tolerance is set by fairing, not by insert or delete.</summary>
public sealed record ConstructionReport(double MaxDeviation, double? Tolerance, int VertexCount);
/// <summary>
/// The fit a Replace (or Import, which is a Replace) made. MaxResidual is the largest Euclidean distance between source and
/// fitted curve, both ways, in chord fractions (m12d §3.6 rule 5). Basis is <c>current</c>, <c>own</c> or <c>exact</c>.
/// The optional fields are expand-only (m12d §5.1); Frame* are null for a source that is not coordinates. FrameResidual is
/// how far behind the sampled leading edge the source curve's own minimum x lies, in chord fractions (the frame's residual).
/// </summary>
public sealed record ImportReport(double MaxResidual, int VertexCount, bool Accepted, string Provenance, string? Basis = null,
    IReadOnlyList<int>? Stations = null, IReadOnlyList<string>? DroppedRows = null, double? FrameLeShift = null,
    double? FrameRotationDegrees = null, double? FrameScale = null, double? SourceThickness = null, double? FrameResidual = null);

/// <summary>Where a Replace takes its shape from (m12d §5.1).</summary>
public abstract record ReplaceSource(string DisplayName, Provenance Provenance)
{
    /// <summary>Selig or Lednicer coordinates: a GEN catalog row or a .dat file.</summary>
    public sealed record Coordinates(string DisplayName, Provenance Provenance, byte[] Selig) : ReplaceSource(DisplayName, Provenance);
    /// <summary>A standalone section document: a My sections entry.</summary>
    public sealed record Record(string DisplayName, Provenance Provenance, byte[] SectionDocument) : ReplaceSource(DisplayName, Provenance);
}

/// <summary>Draft: the draft's scope (shared → every station using the section; unique → this station). BlendChain: every station.</summary>
public enum ReplaceScope { Draft, BlendChain }

/// <summary>
/// One Replace preview. FitResidual and LargestChangeChord are chord fractions; AcceptanceChord is metres (the largest local
/// chord of the stations replaced). Spacing is <c>current</c>, <c>own-&lt;n&gt;</c> or <c>exact</c>. A refused preview has
/// RefusalCode set (CAT-SPACING or CAT-RESIDUAL), its RefusalReason in the operator's words, and no Bytes.
/// </summary>
public sealed record ReplacePreview(IReadOnlyList<int> Stations, string Spacing, double FitResidual, double AcceptanceChord,
    double LargestChangeChord, double LargestChangeAtX, int PointsPerSurface, string? RefusalCode, IReadOnlyList<int>? BlendChain, byte[]? Bytes)
{
    public string? RefusalReason { get; init; }
    /// <summary>Candidate for drawing a refusal only; Apply reads <see cref="Bytes"/> after admission.</summary>
    public byte[]? RefusedBytes { get; init; }
    public double? RefusedResidual { get; init; }
    public ImportReport? Report { get; init; }
}
/// <summary>Whether a profile edit may retarget the foil-wide thickness channel. Keep current is the source-compatible default.</summary>
public enum ThicknessIntent { KeepCurrent, UseSource }

/// <summary>One preview of a thickness-channel edit. Targets are t/c at the scoped assignment stations; residuals are channel minus target.</summary>
public sealed record ThicknessProposal(IReadOnlyList<double> TargetEta, IReadOnlyList<double> TargetThickness, IReadOnlyList<double> Residuals,
    double AffectedEtaStart, double AffectedEtaEnd);

// M1.2c section editor contracts (docs/design/m12c-section-editor.md §5.1). Signatures only; later tracks own the behaviour.
public enum SurfaceSide { Upper, Lower }

/// <summary>One edit of a section draft. Positions are chord fractions.</summary>
public abstract record SectionStep
{
    public sealed record Move(SurfaceSide Side, string VertexId, double X, double Y) : SectionStep;
    public sealed record SetType(SurfaceSide Side, string VertexId, bool Anchor) : SectionStep;
    /// <summary>Insert an anchor that keeps the shape.</summary>
    public sealed record InsertAnchor(SurfaceSide Side, double X) : SectionStep;
    public sealed record SetTangent(SurfaceSide Side, string VertexId, TangentKind Kind, double? AngleDegrees,
        string? KeepHandleId) : SectionStep;
    public sealed record Insert(SurfaceSide Side, double X) : SectionStep;
    public sealed record Delete(SurfaceSide Side, string VertexId) : SectionStep;
    /// <summary>A null side fairs each surface on its own knots.</summary>
    public sealed record Fair(SurfaceSide? Side, double Tolerance, PreserveEnds Ends) : SectionStep;
    public sealed record Rebuild(SurfaceSide? Side, int VertexCount, double Tolerance, PreserveEnds Ends) : SectionStep;
    /// <summary>Import .dat… (DR-M12D-3 a): runs as a Replace from the file's coordinates at the draft's scope.</summary>
    public sealed record Import(byte[] Dat) : SectionStep;
    /// <summary>Rewrites the section block in place, keeping its name (m12d §3.6). Never reaches SectionEdits.Apply.</summary>
    public sealed record Replace(ReplaceSource Source, ReplaceScope Scope) : SectionStep;
    public sealed record MakeUnique : SectionStep;
    public sealed record Thickness(ThicknessIntent Intent) : SectionStep;
    /// <summary>
    /// Sets the edited station's t/c by writing the Thickness curve alone (m12c §11.4.1, Ruling 390); every other station of the
    /// foil keeps its t/c. With <paramref name="Change"/>, <paramref name="Ratio"/> is added to the t/c the station has when the
    /// step lands, so two queued changes are two steps. With <paramref name="AllStations"/> the edited station takes the same value and
    /// every other station moves by the same difference, so nothing swings between them (Ruling 420). A refusal carries its sentence (<see cref="StationThickness"/>).
    /// </summary>
    public sealed record StationThickness(double Ratio, bool Change = false, bool AllStations = false) : SectionStep;
}

/// <summary>
/// What a station-thickness step did, for its receipt. The span is where the Thickness curve changed; ratios are t/c. Lowest and highest are
/// the signed changes of the wing's t/c between root and tip: a step that thickens one station can thin the wing between two others.
/// </summary>
public sealed record StationThicknessChange(double Eta, double Before, double After, double ChangedEtaStart, double ChangedEtaEnd,
    double MaxThicknessRatio, bool IntentChanged)
{
    /// <summary>How many stations moved: 1, or every station of the foil by the same amount.</summary>
    public int Stations { get; init; } = 1;
    public double LowestChange { get; init; }
    public double HighestChange { get; init; }
}

/// <summary>The refusals of <see cref="SectionStep.StationThickness"/> (m12c §11.4.1): the codes and the one definition of their sentences.</summary>
public static class StationThickness
{
    public const string Range = "STATION-THICKNESS-RANGE";
    public const string Locked = "STATION-THICKNESS-LOCKED";
    public const string Held = "STATION-THICKNESS-HELD";
    public const string Between = "STATION-THICKNESS-BETWEEN";
    public const string Swing = "STATION-THICKNESS-SWING";
    public const string Outside = "STATION-THICKNESS-OUTSIDE";

    /// <summary>
    /// The bound on what a step may do between the stations, as a share of the step: how far the t/c may move against it, and how far with it.
    /// Product numbers of the geometry lens (2026-12-30); the Owner may tighten them. With the other stations held the curve has no other
    /// way through close or many stations, and a fairness term does not cure it (measured by the lens).
    /// </summary>
    public const double LargestAgainst = 0.5, LargestWith = 1.5;

    // Rounding of the curve's evaluation, in t/c: the residual that the fit accepts.
    internal const double Rounding = 1e-9;

    /// <summary>Whether the change between the stations, <paramref name="lowest"/> to <paramref name="highest"/>, is within the bound for a step of this size.</summary>
    internal static bool WithinBound(double step, double lowest, double highest)
    {
        var (against, with) = step >= 0 ? (-lowest, highest) : (highest, -lowest);
        return against <= LargestAgainst * Math.Abs(step) + Rounding && with <= LargestWith * Math.Abs(step) + Rounding;
    }

    /// <summary>Whether a step asks for the t/c that the station already has. It is not an edit: no step is made and no byte is rewritten.</summary>
    public static bool AsksForPresent(double present, SectionStep.StationThickness step) => Math.Abs(step.Change ? step.Ratio : step.Ratio - present) <= Rounding;

    /// <summary>
    /// The keys of <see cref="Exception.Data"/> on a refusal: the target t/c (double), the names of the stations that could not hold, and the
    /// change between the stations as <see cref="Changes"/> writes it (null when the refusal is another).
    /// </summary>
    public const string TargetKey = "StationThicknessTarget", StationsKey = "StationThicknessStations", ChangesKey = "StationThicknessChanges";

    /// <summary>The lowest and the highest change of the t/c along the wing, in % of the chord: "−0.12 to +0.50 %".</summary>
    public static string Changes(double lowest, double highest)
    {
        static string Signed(double ratio)
        {
            string text = Math.Abs(ratio * 100).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);
            return text == "0.00" ? text : (ratio < 0 ? "−" : "+") + text;
        }
        return $"{Signed(lowest)} to {Signed(highest)} %";
    }

    private static string Names(IReadOnlyList<string> stations) => stations.Count < 2 ? string.Concat(stations)
        : string.Join(", ", stations.Take(stations.Count - 1)) + " and " + stations[^1];

    private const string WayOn = "Choose All stations in Properties to change every station by the same amount.";

    /// <summary>The sentence of a refusal, with the target as <paramref name="value"/>, written in the unit of the entry.</summary>
    public static string Refusal(string code, string station, string value, IReadOnlyList<string> stations, string? changes) => code switch
    {
        Range => "t/c must stay above 0 % and below 100 %.",
        Held => $"{station} can't be set to {value}: {Names(stations)} could not keep {(stations.Count == 1 ? "its" : "their")} t/c. Nothing changed. " + // COPY-1987
            WayOn,
        Locked => $"{station} can't be set to {value}: a lock or a limit on the Thickness curve holds it. Nothing changed. " +                   // COPY-1988
            "It is written in the .foil file, and this app can't change it.",
        Between => $"{station} can't be set to {value}: between the stations the wing's t/c would go below 0 % or above 100 %. Nothing changed. " + // COPY-1990
            "Try a smaller change.",
        Swing => $"{station} can't be set to {value} alone: with the other stations held, the thickness between the stations would swing by {changes} of chord, " + // COPY-1990
            "too far from the change you asked for. " +
            "Nothing changed. " + WayOn,
        Outside => $"{station} can't be set to {value} with all stations: {Names(stations)} would go below 0 % or above 100 %. Nothing changed. " + // COPY-1990
            $"Choose This station to change {station} alone.",
        _ => throw new ArgumentOutOfRangeException(nameof(code))
    };
}

/// <summary>
/// Derived, never-stored compatible-fit match for one station section (docs/design/cross-profile-abscissa.md §7, Ruling 73/269).
/// <paramref name="Kind"/> is <c>identity</c>, <c>refined</c>, or <c>fitted</c>. Both deviations are sampled lower bounds.
/// </summary>
public sealed record BlendMatch(string Profile, IReadOnlyList<int> Assignments, bool Basis, string Kind,
    double RecordDeviation, double SurfaceDeviationMeters, double SurfaceEta, double LimitMeters, int SharedSpans);

public sealed record SectionStepReport(string Kind, double MaxChange, string MaxChangeOracle, int UpperPoints, int LowerPoints,
    ImportReport? Import, ThicknessProposal? Thickness, IReadOnlyList<string> RowsRemoved, IReadOnlyList<BlendMatch>? Matches = null)
{
    /// <summary>Set by a station-thickness step; null on every other kind.</summary>
    public StationThicknessChange? StationThickness { get; init; }
    /// <summary>The station's t/c that an earlier step had set and that Keep current thickness dropped (m12c §11.4.1); else null.</summary>
    public double? DroppedThickness { get; init; }
}

public sealed record SectionDraftView(string DraftId, string BaseAcceptedId, int Assignment, string Profile,
    SectionScope Scope, ThicknessIntent Intent, long Generation, int Cursor, int StepCount, byte[] Bytes, SectionStepReport? Last);
