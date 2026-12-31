using System.Globalization;
using System.Text.RegularExpressions;
using CfdWorkbench.Core;

namespace CfdWorkbench.Desktop;

public enum ShellMode
{
    Start,
    Opening,
    Workspace,
    SectionEditor,
    Analysis
}

public enum Mode
{
    Start,
    Opening,
    Workspace,
    SectionEditor
}

// The property grid's model (docs/reviews/ui-property-grid.md §10.1): one row type, filled per selection.
public enum IdentityGlyph { Foil, Control, Anchor, End, Handle, Several, Station }
public enum RowKind { Input, Fact, Estimate, Choice, KindList, Action }
public enum UnitFamily { None, Length, Angle, Percent }
public enum RowState { Normal, Warning, Error, Unavailable, Mixed, Locked }
public enum MessageKind { Report, Echo, Warning, Error, Reason, Info }
/// <summary>What a point or handle field moves: its span, its value (the curve's ordinate), or a handle's angle or length.</summary>
public enum RowAxis { None, Span, Value, Angle, Length }
public enum GroupChip { Preview, Checking, Unavailable }

public sealed record RowMessage(string Text, MessageKind Kind);

/// <summary>One option of an enum row; a disabled option names its reason (UI-DEAD-CONTROL, §11.4 Vertical).</summary>
public sealed record RowOption(string Value, string Text, bool Enabled = true, string? Reason = null);

public sealed record SelectionIdentity(IdentityGlyph Glyph, string Title, string? Crumb = null, PointRef? CrumbTarget = null);

public sealed record EmptyState(string Title, string Body);

public sealed record PropertyRow
{
    public required string Key { get; init; }                 // stable: p:from, p:aft, h:angle, w:root …
    public required string Label { get; init; }
    public required RowKind Kind { get; init; }
    public string Value { get; init; } = "";                   // pre-formatted by Quantity (§10.2)
    public string? Unit { get; init; }                         // null only with Dimensionless, or on a prose fact
    public UnitFamily Family { get; init; }                    // the entry grammar of an input; None on prose
    public bool Dimensionless { get; init; }
    public RowState State { get; init; }
    public string? Description { get; init; }                  // help under the row (COPY-117, COPY-149, COPY-159 …)
    public bool DescriptionAlwaysVisible { get; init; }        // a ruled authority line (COPY-159) shows without focus (B)
    public RowMessage? Message { get; init; }
    public string? AutomationName { get; init; }               // inputs, Type and Kind (§10.5)
    public string? HelperText { get; init; }                   // a locked fact's reason (§10.5 "Help text")
    public IReadOnlyList<RowOption>? Options { get; init; }
    public bool Nudge { get; init; }                           // point and handle fields only (DR-UID-2)
    public bool MustBePositive { get; init; }                  // a length that is refused at ≤ 0 (COPY-106)
    public bool AngleBounded { get; init; }                    // a rail or dihedral angle in (−90°, 90°) (COPY-158)
    public string? Subhead { get; init; }                      // "Handle toward the root" above a Corner handle's rows
    public PointRef? Target { get; init; }                     // the point an input or Kind list edits
    public RowAxis Axis { get; init; }                         // what a point or handle input moves (None elsewhere)
    public bool Group { get; init; }                           // a typed value of several points on one curve (design group-move §3.6)
    public GroupValueMode EntryMode { get; init; }             // Group rows: Set to or Move by; the value row's inline switch shows the one chosen
    public string? Placeholder { get; init; }                  // the text a Group field shows while empty ("Mixed", "0")
    public (bool Millimetres, bool AllStations, string Station)? ThicknessChoice { get; init; }  // the station-thickness field only: its two switches (m12c §11.4.1)

    public bool IsEditable => Kind is RowKind.Input or RowKind.Choice or RowKind.KindList;

    /// <summary>The one line a fact or estimate row speaks (§10.5, PG-01, PG-24); null on every other kind.</summary>
    public string? SpokenText => Kind is RowKind.Fact or RowKind.Estimate ? Speech.Line(this) : null;
}

public sealed record PropertyGroup(
    string Id,
    string Title,
    string Summary,
    bool Collapsible,
    IReadOnlyList<PropertyRow> Rows,
    IReadOnlyList<RowMessage> Notes,
    GroupChip? Chip = null,
    RowMessage? Lead = null,
    bool Continues = false);   // B (DR-CELL-1): the rows continue the group before it, under its twirl (no header)

public sealed record PropertiesModel(
    SelectionIdentity? Identity,
    IReadOnlyList<PropertyGroup> Groups,
    PropertyGroup? Wing,
    RowMessage? Banner = null,
    EmptyState? Empty = null,
    string? AvailabilityStatus = null,   // COPY-160 for the status line while an estimate is unavailable
    string? TierChip = null)             // A3a: the run's tier label, a pill under the identity (the mockup's chip), never a row
{
    /// <summary>The groups in display order: the selection's groups, then the Wing, always last (CAD-17, UI-36).</summary>
    public IReadOnlyList<PropertyGroup> Blocks => Wing is null ? Groups : [.. Groups, Wing];
}

/// <summary>
/// What the model needs beyond the selection: the plan, the shell's preview and checking states, the points of any of
/// the five curves (<see cref="WorkbenchController.CurveFor"/>; the plan's two rails when absent), and the placed frame
/// at a station (<see cref="Placement.Frame"/>, F-12).
/// </summary>
public sealed record PropertiesContext(
    PlanformView? Plan = null,
    bool Preview = false,
    bool Checking = false,
    bool NotChecked = false,
    Func<string, CurveView?>? Curves = null,
    Func<double, StationFrame?>? Frame = null,
    SectionContext? Section = null,
    Func<int, string>? StationSource = null,
    CfdWorkbench.Analysis.AnalysisViewModel? Analysis = null,
    GestureLimit? Limit = null,
    string? ConditionsSummary = null,    // COPY-280: the collapsed Conditions group's line, from the band's live values
    GroupValueMode GroupMode = GroupValueMode.SetTo,   // design group-move §3.6: the value row's entry mode, kept while the selection is kept
    string? GroupHold = null,            // design group-move §3.3: the applied move and binding point of a group drag in progress
    StationPanelState? Stations = null,  // S1: the slice and station verbs' reasons, the Checking state and the open flyout
    TipCornerState? TipCorners = null);  // the accepted revision's tip-corner facts (spec B1); null while they are computed

/// <summary>What the controller knows about the slice and station verbs: why they are unavailable, the Checking state and the open flyout.</summary>
public sealed record StationPanelState(string? AddReason, string? RemoveReason, bool Checking, WorkbenchController.StationFlyout? Flyout, string? MatchReason = null);

/// <summary>
/// The open section draft as the Properties pane shows it (design §11.4): both surfaces of the cursor bytes, the section's
/// facts at the edited station, and the facts at each station that uses the section (its name and placed readouts).
/// </summary>
public sealed record SectionContext(
    SectionMode Mode,
    CurveView Upper,
    CurveView Lower,
    SectionFacts Facts,
    string Station,
    IReadOnlyList<(string Station, SectionFacts Facts)> Stations,
    IReadOnlyList<BlendMatch>? Matches = null,
    string? BasisStation = null,
    bool ThicknessInMillimetres = false,
    bool ThicknessAllStations = false,
    (double Value, double X)? MaxCamber = null)
{
    /// <summary>The context of the controller's open section, or null outside the mode.</summary>
    public static SectionContext? Of(WorkbenchController controller)
    {
        ArgumentNullException.ThrowIfNull(controller);
        if (controller.Section is not { } mode || controller.CurrentProjection is not { } projection ||
            controller.SectionCurve(SurfaceSide.Upper) is not { } upper || controller.SectionCurve(SurfaceSide.Lower) is not { } lower)
            return null;
        var bytes = mode.Draft.Bytes;
        var stations = new List<(string, SectionFacts)>();
        for (int index = 0; index < projection.Assignments.Count; index++)
            if (index == mode.Draft.Assignment || projection.Assignments[index].ProfileName == mode.Draft.Profile)
                stations.Add((SectionPoints.StationName(projection, index), Sections.Facts(bytes, index)));
        var (_, _, matches) = Compatible.Summary(bytes);
        string? basisStation = null;
        if (matches.FirstOrDefault(item => item.Basis) is { Assignments.Count: > 0 } basis)
            basisStation = string.Join(" and ", basis.Assignments.Select(index => SectionPoints.StationName(projection, index)));
        return new SectionContext(mode, upper, lower, Sections.Facts(bytes, mode.Draft.Assignment),
            SectionPoints.StationName(projection, mode.Draft.Assignment), stations, matches, basisStation, controller.SectionThicknessInMillimetres, controller.SectionThicknessAllStations,
            StationSamples.Of(bytes, mode.Draft.Assignment) is { } shape ? (shape.MaxCamber, shape.MaxCamberX) : null);
    }
}

/// <summary>Copy rows the grid shows (DESIGN.md §7; docs/reviews/ui-property-grid.md §9).</summary>
public static class PropertyCopy
{
    public const string ControlDescription = "A control point pulls the curve toward it. The curve does not pass through it.";   // COPY-117
    public const string AnchorDescription = "An anchor point is on the curve. Its handles set the curve's direction on each side."; // COPY-149
    public const string Smooth = "Handles stay in line. Their lengths can differ.";                                                // COPY-150
    public const string Symmetric = "Handles stay in line and equal in length.";                                                   // COPY-151
    public const string Corner = "Each handle moves on its own. The curve can turn a corner here.";                                // COPY-152
    public const string AnchorOption = "Anchor point";
    public const string AddsHandles = " Choosing Anchor point adds handles (the rail gains up to 3 points).";                      // COPY-153
    public const string ControlOption = "Control point";
    public const string RootMirrorHandle = "Square to the centre line (root mirror). Only its length can change.";                // COPY-156
    public const string RootChordAuthority =
        "This is the root chord. Typing here moves only this point; Root chord under Wing rescales the planform.";              // COPY-159
    public const string KeepsThisHandle = "Keeps this handle; the other one moves.";                                               // COPY-162
    public const string OtherHandleStays = "The other handle does not move.";
    public const string AngleReference = "Angles are measured from the span axis, + aft.";                                         // COPY-164
    public const string PendingType = "Press Return to change the type, or Esc to keep it.";                                       // COPY-166
    public const string AngleRunStops = "Stops here: the angle stays between −90° and 90° from the span axis.";                   // COPY-170
    public const string TipCloses = "Tip closes — edit the tip station";                                                           // COPY-108
    public const string SetInWorkspace = "Set these in the workspace.";                                                            // COPY-122
    public const string EmptyTitle = "No foil open";                                                                               // COPY-136
    public const string EmptyBody = "Open or start a foil. Whatever you select in it shows its properties here.";                  // COPY-137
    public const string SelectOne = "Select one point to change it.";
    public const string FoilNote = "Select a point or a station to see its properties here. Set span and chords under Wing.";
    public const string LeadingRootFixed = "Fixed: the leading edge starts at the root.";
    public const string TrailingRoot = "On the centre line; its tangent is square to it (root mirror).";
    public const string TipEndMoves = "At the tip; moves fore and aft only.";
    public const string RootHandleMoves = "Moves along the span only (root mirror).";
    public const string NotChecked = "Points can’t be moved because this foil couldn’t be checked. Nothing changed.";
    public const string DihedralAngleReference = "Angles are measured from the span axis, + up.";                            // COPY-164, Dihedral (MC-21)
    // M1.2b2 §11.4 copy rows.
    public const string LockedDihedralRoot = "The dihedral root is at the centre line. It can't be moved.";
    public const string CoupledRoot = "The root end and its handle move together (root mirror).";
    public const string ThicknessClamp = "t/c must stay above 0 % and below 100 %.";

    /// <summary>The twist clamp reason, its number Core's domain through the placed-angle formatter the probe uses (§11.4).</summary>
    public static string TwistClamp =>
        $"Twist is limited to ±{Quantity.PlacedAngle(Geometry.TwistDomainDegrees)}° — larger angles can't be checked yet.";

    /// <summary>COPY-168 (MC-19): a typed twist or t/c that Core clamped, with Core's number.</summary>
    public static string Clamped(string typed, string reached, bool largest) =>
        $"{typed.Trim()} typed; set to {reached}, the {(largest ? "largest" : "smallest")} that can be checked.";

    /// <summary>COPY-171 (MC-22): under Smooth, a channel handle's value moves the other handle onto the line.</summary>
    public static string SmoothChannel(string valueLabel) => $"Changing one handle's {valueLabel} moves the other onto the line.";

    /// <summary>
    /// §11.4 "Committed move", one site for the Plan, the elevations and Properties: the point, the change of its value in
    /// the curve's display unit (or of its span when only the span moved), then the curve's summary quantity — MAC for
    /// the rails, the tip height or twist, the largest t/c. The numbers are the operation's own.
    /// </summary>
    public static string CommittedMove(PointView before, PointView after, CurveView curve, double? macMeters, double? maxThicknessRatio)
    {
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(after);
        ArgumentNullException.ThrowIfNull(curve);
        var rows = PropertiesView.Curves[after.Curve];
        string name = rows.Name.ToLowerInvariant() + " " + PointName(after, curve);
        double scale = PropertiesView.FieldScale[rows.ValueFamily];
        double valueDelta = (after.Ordinate - before.Ordinate) * scale;
        string moved = Math.Abs(valueDelta) >= 0.005 || Math.Abs(after.SpanMeters - before.SpanMeters) < 0.000005
            ? $"Moved {name} by {Quantity.WithUnit(Quantity.Typed(valueDelta), rows.ValueUnit)}."
            : $"Moved {name} along the span by {Quantity.WithUnit(Quantity.TypedLength(after.SpanMeters - before.SpanMeters), "mm")}.";
        var tip = curve.Points.FirstOrDefault(point => point.Role == PointRole.TipEnd);
        string? summary = after.Curve switch
        {
            "dihedral" when tip is not null => $"Tip height {Quantity.WithUnit(Quantity.TypedLength(tip.Ordinate), "mm")}.",
            "twist" when tip is not null => $"Tip twist {Quantity.WithUnit(Quantity.PlacedAngle(tip.Ordinate), "°")}.",
            "thickness" when maxThicknessRatio is { } ratio && double.IsFinite(ratio) =>
                $"Max t/c {Quantity.WithUnit(Quantity.PlacedPercent(ratio * 100), "%")}.",
            "leading" or "trailing" when macMeters is { } mac && double.IsFinite(mac) => $"MAC {Quantity.WithUnit(Quantity.TypedLength(mac), "mm")}.",
            _ => null
        };
        return summary is null ? moved : moved + " " + summary;
    }

    /// <summary>"point 5", "root end", "tip end", or "point 4 handle toward the tip".</summary>
    private static string PointName(PointView point, CurveView curve)
    {
        if (point.Role == PointRole.RootEnd) return "root end";
        if (point.Role == PointRole.TipEnd) return "tip end";
        if (point.Role == PointRole.AnchorHandle && curve.Points.FirstOrDefault(item => item.Id == point.AnchorId) is { } anchor)
            return $"point {anchor.Index + 1} handle toward the {(point.Index > anchor.Index ? "tip" : "root")}";
        return $"point {point.Index + 1}";
    }

    /// <summary>COPY-248 (Ruling 96): the held tip chord, beside its value in the Wing block.</summary>
    public static string AtMinimum(double tipMeters) => $"{Quantity.TypedLength(tipMeters)} mm · minimum";

    /// <summary>COPY-249 (Ruling 96): the action on a refused typed chord, never applied by itself.</summary>
    public static string UseValue(string value) => $"Use {value}";

    public static string NotANumber(string field) => $"Enter a number. {field} is unchanged.";                                    // COPY-118
    public static string NotPositive(string field) => $"Enter a length greater than 0 mm. {field} is unchanged.";                 // COPY-106
    public static string AngleOutOfRange(string field, string sense = "aft") =>
        $"Enter an angle between −90° and 90°, from the span axis, + {sense}. {field} is unchanged.";                             // COPY-158
    public static string UnavailableStatus(string what, string reason) => $"{what} unavailable — {reason}.";               // COPY-160
    public static string Unavailable(string reason) => $"Unavailable — {reason}. Undo, or edit again, to recompute.";             // COPY-155
    public static string PendingKind(string kind, string kept) =>
        $"Press Return to make it {kind}, or Esc to keep {kept}.";                                                                 // COPY-167 (an enum, DR-CELL-2)
    public static string FractionHint(string value) => $"{value} % — for 12 %, type 12 or 0.12 × 100.";                          // COPY-169
    public static string NudgeHelp(string unit) =>
        $"Up and Down arrows step 0.1 {unit}; with Command (Ctrl on Windows) 0.01; with Shift 1. Release to apply; Esc cancels."; // COPY-163
    public static string KindDescription(TangentKind kind) => kind switch
    {
        TangentKind.Smooth => Smooth,
        TangentKind.Symmetric => Symmetric,
        _ => Corner
    };
}

/// <summary>
/// The group-move strings (design group-move-node-m §5, §5a; Rulings 107, 111, 116), behind one lookup so a wording change is a
/// data change. Tokens: n, curve ("trailing edge"), axis ("aft", "dihedral", "twist", "thickness", "span"), point, value (with
/// its unit), end-chord ("Tip chord" or "Root chord").
/// </summary>
public static class GroupCopy
{
    private static readonly IReadOnlyDictionary<string, string> Templates = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["G1"] = "Moving <n> <curve> points.",
        ["G2"] = "Moved <n> <curve> points.",
        ["G2.end"] = " <end-chord> <value> mm.",
        ["G3"] = "<point> is locked. Deselect it to move the others.",
        ["G4"] = "The <point> can't move along the span, so the selection moves in <axis> only.",
        ["G4.none"] = "The <point> can't change, so the selection holds.",
        ["G5"] = "Handles move on their own, or with their anchor. Deselect the handle or select its anchor.",
        ["G6"] = "The selection is held by point <n>. Points can't close up on a neighbour.",
        ["G7"] = "Select points on one curve to move them together.",
        ["G9"] = "Points can't share a position along the span. Move them by an amount instead.",
        ["G11"] = "Set <axis> of <n> points to <value>.",
        ["G12"] = "Moved <n> points by <value> in <axis>.",
        ["G13"] = "Point <n> would leave its allowed range (<min> to <max>)."   // COPY-400, approved - Ruling 120 (each bound carries its unit through Quantity.WithUnit)
    };

    /// <summary>The From root row's hint and tag, as the approved mockup draws them (group-move-node-m.html, option C); the row allows Move by only.</summary>
    public const string SetToNotOffered = "Set to is not offered: points can't share a position.";
    public const string MoveByTag = "move by";

    public static string Text(string id, params (string Token, string Value)[] tokens)
    {
        string text = Templates[id];
        foreach (var (token, value) in tokens) text = text.Replace("<" + token + ">", value, StringComparison.Ordinal);
        return text;
    }

    /// <summary>The curve noun for running text ("trailing edge", "twist").</summary>
    public static string Curve(string curve) => PropertiesView.Curves[curve].Name.ToLowerInvariant();

    /// <summary>The value row's own axis word: "aft" on the rails, else the curve's name.</summary>
    public static string Axis(string curve) => curve is "leading" or "trailing" ? "aft" : Curve(curve);
}

/// <summary>One formatter per quantity (DR-UID-1, §10.2). Read-only text uses U+2212 for a negative number.</summary>
public static class Quantity
{
    public const char Minus = '−';

    public static string TypedLength(double meters) => Text(meters * 1000, "0.00");
    public static string DerivedLength(double meters) => Text(meters * 1000, "0.0");
    public static string PlacedAngle(double degrees) => Text(degrees, "0.00");
    public static string DerivedAngle(double degrees) => Text(degrees, "0.0");
    public static string PlacedPercent(double percent) => Text(percent, "0.00");
    public static string MaxThickness(double ratio) => Text(ratio * 100, "0.0");
    public static string AspectRatio(double value) => Text(value, "0.00");
    public static string AreaSquareCentimetres(double squareMeters) => Text(squareMeters * 10_000, "0");
    public static string Eta(double eta) => Text(eta, "0.000");
    public static string Delta(double value) => (value > 0 ? "+" : "") + Text(value, "0.00");

    /// <summary>A typed value in its field's unit (mm, °, %) at 0.01, as an echo shows it.</summary>
    public static string Typed(double fieldValue) => Text(fieldValue, "0.00");

    /// <summary>A formatted value with its unit as copy writes it: "−1.00°", "12.40 mm", "0.30 %".</summary>
    public static string WithUnit(string value, string unit) => unit == "°" ? value + "°" : value + " " + unit;

    /// <summary>The text an input shows: the same digits with an ASCII minus, which every keyboard can type back.</summary>
    public static string ForField(string shown) => shown.Replace(Minus, '-');

    private static string Text(double value, string format)
    {
        string text = value.ToString(format, CultureInfo.InvariantCulture);
        if (text.TrimStart('-').All(c => c is '0' or '.')) text = text.TrimStart('-');   // never "−0.00"
        return text.StartsWith('-') ? Minus + text[1..] : text;
    }
}

/// <summary>Spoken lines for facts and estimates (§10.5, PG-24: abbreviations spoken in full).</summary>
public static class Speech
{
    public static string Unit(string? unit) => unit switch
    {
        "mm" => "millimetres",
        "°" => "degrees",
        "%" => "percent",
        "cm²" => "square centimetres",
        "b²/S" => "b squared over S",
        null => "",
        _ => unit
    };

    public static string Label(string label) => label switch
    {
        "AR" => "AR, aspect ratio",
        "Max t/c" => "Max t over c",
        "t/c" => "t/c, t over c",
        _ => label
    };

    public static string Line(PropertyRow row)
    {
        string label = Label(row.Label);
        if (row.State == RowState.Mixed) return $"{label}, mixed";
        if (row.State == RowState.Unavailable) return $"{label}, unavailable";
        string value = row.Value.Replace(Quantity.Minus.ToString(), "minus ", StringComparison.Ordinal);
        string approx = row.Kind == RowKind.Estimate ? "approximately " : "";
        string unit = row.Unit is null ? "" : " " + Unit(row.Unit);
        string locked = row.State == RowState.Locked ? ", locked" : "";
        return $"{label}, {approx}{value}{unit}{locked}";
    }
}

/// <summary>A parsed field entry in the field's own unit (mm, °, %).</summary>
public sealed record ParsedEntry(double Value, bool IsExpression, IReadOnlyList<string> References);

/// <summary>
/// The entry grammar per unit family (§10.2, MC-4). A bare number is in the field's unit; expressions take + − × ÷ and
/// parentheses. Lengths are Core's A4.8 grammar (LengthExpression: mm · cm · m and #span, #root_chord, #tip_chord).
/// </summary>
public static partial class UnitEntry
{
    private static readonly Dictionary<string, string> ReferenceNames = new(StringComparer.Ordinal)
    {
        ["span"] = "Span",
        ["root_chord"] = "Root chord",
        ["tip_chord"] = "Tip chord"
    };

    public static bool TryParse(string? text, UnitFamily family, IReadOnlyDictionary<string, double> referencesMeters,
        out ParsedEntry entry)
    {
        entry = new ParsedEntry(double.NaN, false, []);
        if (string.IsNullOrWhiteSpace(text)) return false;
        string normal = text.Replace(Quantity.Minus, '-').Replace('×', '*').Replace('÷', '/').Trim();
        double value;
        if (family == UnitFamily.Length)
        {
            try { value = LengthExpression.ParseMeters(normal, referencesMeters) * 1000; }
            catch (ContractError) { return false; }
        }
        else
        {
            if (normal.Contains('#', StringComparison.Ordinal)) return false;
            if (!new ScalarParser(normal, family).TryParse(out value)) return false;
        }
        if (!double.IsFinite(value)) return false;
        var references = Reference().Matches(normal).Select(match => match.Groups[1].Value)
            .Where(ReferenceNames.ContainsKey).Distinct().ToArray();
        entry = new ParsedEntry(value, !PlainNumber().IsMatch(normal), references);
        return true;
    }

    /// <summary>COPY-157, or COPY-161 when the expression names a reference; null for a plain number.</summary>
    public static string? Echo(string typed, ParsedEntry entry, string unit)
    {
        if (!entry.IsExpression) return null;
        string shown = Quantity.WithUnit(Quantity.Typed(entry.Value), unit);
        if (entry.References.Count == 0) return $"{typed.Trim()} = {shown}.";
        string names = string.Join(" and ", entry.References.Select(name => ReferenceNames[name]));
        return $"{typed.Trim()} = {shown} (set once; doesn’t follow {names})";
    }

    /// <summary>MC-20: a t/c typed under 1 % is taken as typed, never reinterpreted, and says how to type a fraction.</summary>
    public static RowMessage? Hint(ParsedEntry entry, UnitFamily family) =>
        family == UnitFamily.Percent && entry.Value is > 0 and < 1
            ? new RowMessage(PropertyCopy.FractionHint(Quantity.PlacedPercent(entry.Value)), MessageKind.Warning)
            : null;

    [GeneratedRegex(@"^\s*-?(\d+(\.\d*)?|\.\d+)\s*$")]
    private static partial Regex PlainNumber();

    [GeneratedRegex(@"#([a-z_]+)")]
    private static partial Regex Reference();

    // Scalar arithmetic with a unit on each number: ° · deg · rad for angles, % for t/c.
    private sealed class ScalarParser(string text, UnitFamily family)
    {
        private int index;

        public bool TryParse(out double value)
        {
            value = double.NaN;
            try
            {
                value = Sum(0);
                Skip();
                return index == text.Length;
            }
            catch (FormatException) { return false; }
        }

        private double Sum(int depth)
        {
            double left = Product(depth);
            while (true)
            {
                Skip();
                if (Peek is not ('+' or '-')) return left;
                char op = text[index++];
                double right = Product(depth);
                left = op == '+' ? left + right : left - right;
            }
        }

        private double Product(int depth)
        {
            double left = Unary(depth);
            while (true)
            {
                Skip();
                if (Peek is not ('*' or '/')) return left;
                char op = text[index++];
                double right = Unary(depth);
                if (op == '/' && right == 0) throw new FormatException("division by zero");
                left = op == '*' ? left * right : left / right;
            }
        }

        private double Unary(int depth)
        {
            Skip();
            if (Peek == '-') { index++; return -Unary(depth); }
            if (Peek == '+') { index++; return Unary(depth); }
            return Primary(depth);
        }

        private double Primary(int depth)
        {
            Skip();
            if (Peek == '(')
            {
                if (depth > 16) throw new FormatException("nesting too deep");
                index++;
                double inner = Sum(depth + 1);
                Skip();
                if (Peek != ')') throw new FormatException("unclosed parenthesis");
                index++;
                return inner;
            }
            int start = index;
            while (Peek is >= '0' and <= '9' or '.') index++;
            if (index == start || !double.TryParse(text[start..index], NumberStyles.AllowDecimalPoint,
                    CultureInfo.InvariantCulture, out double number))
                throw new FormatException("number expected");
            Skip();
            return number * UnitFactor();
        }

        private double UnitFactor()
        {
            foreach (var (unit, factor) in Units())
                if (string.CompareOrdinal(text, index, unit, 0, unit.Length) == 0 &&
                    (index + unit.Length == text.Length || !char.IsAsciiLetter(text[index + unit.Length])))
                {
                    index += unit.Length;
                    return factor;
                }
            if (index < text.Length && (char.IsAsciiLetter(text[index]) || text[index] is '°' or '%'))
                throw new FormatException("a unit of another family");
            return 1;
        }

        private (string Unit, double Factor)[] Units() => family switch
        {
            UnitFamily.Angle => [("°", 1), ("deg", 1), ("rad", 180 / Math.PI)],
            UnitFamily.Percent => [("%", 1)],
            _ => []
        };

        private void Skip() { while (index < text.Length && char.IsWhiteSpace(text[index])) index++; }
        private char Peek => index < text.Length ? text[index] : '\0';
    }
}

/// <summary>
/// The thickness of a section at the edited station (m12c §11.4.1): the entry grammar, the steps and the sentences that the field,
/// the menus, the palette and the strip share. mm = t/c × the station's chord, in both unit systems, as every length in Properties.
/// </summary>
public static class SectionThickness
{
    public const string RowKey = "sec:thickness";

    // simplify: one step size (Marine-CAD lens); typing is the fine channel. Upgrade when the human asks for another step, or when
    // the field nudge is on for Windows.
    private const double StepRatio = 0.005, StepMeters = 0.0005;

    /// <summary>What the choice All stations | This station starts at, and so which of the two stands first (Ruling 420; the human's answer, 2026-12-30).</summary>
    public const bool AllStationsAtStart = true;

    public static string Label(string station) => $"Thickness at {station}";                                                          // COPY-1980
    public static string Unit(bool millimetres) => millimetres ? "mm" : "% chord";                                                    // COPY-1981
    public static string Scope(bool allStations) => allStations ? "All stations" : "This station";                                        // COPY-1981
    public static string Verb(bool thicken) => thicken ? "Thicken" : "Thin";                                                          // COPY-1982, COPY-1983
    /// <summary>The step as the button's face and every title name it: 0.5 in both units, by StepRatio and StepMeters.</summary>
    private const string StepText = "0.5";
    public static string Face(bool thicken) => $"{Verb(thicken)} {StepText}";                                                       // COPY-1982, COPY-1983
    public static string StepTitle(bool thicken, bool millimetres, bool allStations = false, string station = "this station") =>          // COPY-1982, COPY-1983
        $"{Verb(thicken)}{(allStations ? " all stations" : "")} by {StepText} {Unit(millimetres)}{(allStations && millimetres ? " at " + station : "")}";
    public static string Help(string station) =>
        $"Sets the Thickness curve at {station}; \"+0.3\" changes it by that amount. It is not a lock: a later edit of the Thickness curve can change it.";               // COPY-1989
    public static string Fact(double ratio, double chordMeters, bool millimetres, bool allStations, string station) => (millimetres    // COPY-1999
        ? $"= {Quantity.Typed(ratio * 100)} % of {station}'s chord ({Quantity.TypedLength(chordMeters)} mm)"
        : $"= {Quantity.TypedLength(ratio * chordMeters)} mm at {Quantity.TypedLength(chordMeters)} mm chord") +
        (allStations ? " · every station's t/c changes by the same amount" : "");

    public static string Shown(double ratio, double chordMeters, bool millimetres) =>
        millimetres ? Quantity.TypedLength(ratio * chordMeters) : Quantity.Typed(ratio * 100);

    /// <summary>One press of Thicken or Thin: a change, so Core adds it to the t/c the station has when the step lands.</summary>
    public static SectionStep.StationThickness Step(bool thicken, bool millimetres, bool allStations, double chordMeters) =>
        new((thicken ? 1 : -1) * (millimetres ? StepMeters / chordMeters : StepRatio), Change: true, allStations);

    /// <summary>
    /// Parses an entry: the grammar of a section point's x, in the unit typed or else the switch's. An entry whose first character is
    /// + or − is a change as a whole; any other is a target as a whole, so a leading minus is never a negative target. Returns the
    /// refusal, or null with the step set.
    /// </summary>
    public static string? Parse(string? text, string label, double chordMeters, bool millimetres, bool allStations, out SectionStep.StationThickness? step,
        out bool inMillimetres, out RowMessage? hint)
    {
        (step, hint) = (null, null);
        string typed = (text ?? "").Trim();
        bool length = SectionPoints.HasLengthUnit(typed);
        inMillimetres = length || millimetres && !typed.Contains('%', StringComparison.Ordinal);
        // A number with no unit goes through the plain arithmetic in either position; only a typed length needs the length grammar.
        if (!UnitEntry.TryParse(typed, length ? UnitFamily.Length : UnitFamily.Percent, new Dictionary<string, double>(), out var entry))
            return PropertyCopy.NotANumber(label);
        bool change = typed[0] is '+' or '-' or Quantity.Minus;
        step = new(inMillimetres ? entry.Value / 1000 / chordMeters : entry.Value / 100, change, allStations);
        if (!change && !inMillimetres) hint = UnitEntry.Hint(entry, UnitFamily.Percent);
        return null;
    }

    /// <summary>A refused step's sentence, with its target in the unit of the entry or else of the switch.</summary>
    public static string Refusal(ContractError error, string station, double chordMeters, bool millimetres) =>
        error.Data[StationThickness.TargetKey] is double target && error.Data[StationThickness.StationsKey] is IReadOnlyList<string> stations
            ? StationThickness.Refusal(error.Code, station, $"{Shown(target, chordMeters, millimetres)} {(millimetres ? "mm" : "%")}", stations,
                error.Data[StationThickness.ChangesKey] as string)
            : error.Reason ?? error.Code;

    /// <summary>COPY-1984, and COPY-1985 when the step also took the station t/c back from the section.</summary>
    public static string Receipt(StationThicknessChange change, string station, double chordMeters, double halfSpanMeters) =>
        $"{Label(station)}: {Quantity.Typed(change.Before * 100)} % → {Quantity.Typed(change.After * 100)} % of chord " +
        $"({Quantity.TypedLength(change.Before * chordMeters)} → {Quantity.TypedLength(change.After * chordMeters)} mm). " +
        // Before the rest: the strip trims a long report at its end, and this is the one summary of a curve the mode does not show.
        $"Max t/c {Quantity.MaxThickness(change.MaxThicknessRatio)} %. {BetweenStations(change)}" +
        (change.Stations > 1 ? "" : $" The Thickness curve changed between {Quantity.TypedLength(change.ChangedEtaStart * halfSpanMeters)} and " +
        $"{Quantity.TypedLength(change.ChangedEtaEnd * halfSpanMeters)} mm from the root; the other stations keep their t/c.") +
        (change.IntentChanged ? " Station t/c now comes from the Thickness curve, no longer from this section. " +
            "Moving this section's points no longer changes it." : "");

    /// <summary>What the step did to the wing between the stations, against the step too (COPY-1984). It also stands under the field after a step of one station; for all stations the strip says it alone.</summary>
    public static string BetweenStations(StationThicknessChange change) => change.Stations > 1
        ? $"The t/c of all {change.Stations} stations changed by {Quantity.Delta(change.HighestChange * 100)} % of chord." :
        $"Between stations the thickness changed by {StationThickness.Changes(change.LowestChange, change.HighestChange)}.";

    /// <summary>COPY-1986: the curve is back at the state it had when the edit began, and what that dropped.</summary>
    public static string BackToCurve(double? dropped, string station) =>
        "Station t/c now comes from the Thickness curve. The curve is as it was when this edit began" +
        (dropped is double ratio ? $", so the {Quantity.Typed(ratio * 100)} % set at {station} is dropped. Undo steps back to it." : ".");
}

/// <summary>
/// One curve's row set (§10.1, MC-17): rows are data, never layout. <see cref="ValueFamily"/> is the value's unit family
/// (its scale is <see cref="PropertiesView.FieldScale"/>); <see cref="Noun"/> names the curve in copy ("the rail gains");
/// <see cref="AngleSense"/> is the positive sense of a handle angle (COPY-158, COPY-164).
/// </summary>
public sealed record CurveRows(string Name, string ValueLabel, string ValueUnit, UnitFamily ValueFamily, string AngleLabel,
    bool HandlesByAngle, string Noun = "rail", string AngleSense = "aft")
{
    /// <summary>The name in a context-menu row, which is title case ("Rebuild Trailing Edge…", as "Make Anchor Point").</summary>
    public string MenuName => CultureInfo.InvariantCulture.TextInfo.ToTitleCase(Name);
}

public static class PropertiesView
{
    /// <summary>
    /// The per-curve table. Which handles are typed by angle comes from Core's channel table
    /// (<see cref="ChannelUnit.HandleTyping"/>); Twist and Thickness clamps are Core's (MC-19).
    /// </summary>
    public static readonly IReadOnlyDictionary<string, CurveRows> Curves = new Dictionary<string, CurveRows>(StringComparer.Ordinal)
    {
        ["leading"] = Row("leading", "Leading edge", "Aft", "mm", UnitFamily.Length, "Angle", "rail", "aft"),
        ["trailing"] = Row("trailing", "Trailing edge", "Aft", "mm", UnitFamily.Length, "Angle", "rail", "aft"),
        ["dihedral"] = Row("dihedral", "Dihedral", "Height", "mm", UnitFamily.Length, "Dihedral angle", "curve", "up"),
        ["twist"] = Row("twist", "Twist", "Twist", "°", UnitFamily.Angle, "Twist", "curve", "aft"),
        ["thickness"] = Row("thickness", "Thickness", "t/c", "%", UnitFamily.Percent, "t/c", "curve", "aft")
    };

    /// <summary>The one unit table: a field's number per SI unit (metres → mm, degrees → °, chord fraction → %).</summary>
    // The one degrees-per-radian site in this file (PlacementRule_RadiansConstant_SingleSiteInSource).
    private const double DegreesPerRadian = 180 / Math.PI;

    public static readonly IReadOnlyDictionary<UnitFamily, double> FieldScale = new Dictionary<UnitFamily, double>
    {
        [UnitFamily.Length] = 1000,
        [UnitFamily.Angle] = 1,
        [UnitFamily.Percent] = 100
    };

    private static CurveRows Row(string curve, string name, string value, string unit, UnitFamily family, string angle, string noun,
        string sense) =>
        new(name, value, unit, family, angle, Channels.Unit(curve).HandleTyping == Channels.AngleAndLength, noun, sense);

    public static PropertiesModel Build(
        Selection selection,
        AuthoredProjection? projection,
        WingEstimates? estimates,
        ShellMode mode,
        PropertiesContext? context = null)
    {
        if (projection is null)
            return new PropertiesModel(null, [], null, Empty: new EmptyState(PropertyCopy.EmptyTitle, PropertyCopy.EmptyBody));
        context ??= new PropertiesContext();
        var plan = context.Plan;
        Func<string, CurveView?>? curves = context.Curves ?? (plan is null ? null : curve => Rail(plan, curve));
        var groups = new List<PropertyGroup>();
        // A3a: the Analysis rows come before the section branch, because a section draft hidden by the toggle is still open.
        if (mode == ShellMode.Analysis && context.Analysis is { } analysis)
            return AnalysisModel(selection, projection, estimates, analysis, context, groups);
        if (context.Section is { } section)
        {
            // The section mode (§11.4): a section point's rows, the Section group always, the Wing read-only (COPY-122).
            var sectionIdentity = selection is Selection.Points { Items.Count: 1 } chosen &&
                                  chosen.Items[0] is { Curve: "upper" or "lower" } reference &&
                                  (reference.Curve == "upper" ? section.Upper : section.Lower).Points.Any(point => point.Id == reference.VertexId)
                ? SectionPointRows(reference, section, groups)
                : SectionOnly(section, groups);
            var (sectionWing, sectionAvailability) = Wing(projection, estimates, ShellMode.SectionEditor, context);
            return new PropertiesModel(sectionIdentity, groups, sectionWing, AvailabilityStatus: sectionAvailability);
        }
        var identity = selection switch
        {
            Selection.Station station when station.Index >= 0 && station.Index < projection.Assignments.Count =>
                StationRows(station, projection, plan, context.Frame, context.StationSource, groups, context.Stations),
            Selection.Slice slice when plan is not null => SliceRows(slice, plan, context.Frame, context.Stations, groups),
            Selection.Points { Items.Count: > 1 } points when curves is not null => SeveralRows(points, curves, groups, context.GroupMode, context.GroupHold),
            Selection.Points { Items.Count: 1 } points when curves is not null && Find(curves, points.Items[0]) is { } point =>
                PointRows(point, curves(point.Curve)!, context.NotChecked, groups),
            _ => FoilRows(projection, groups)
        };
        bool showTipGroup = selection is Selection.Foil
            || selection is Selection.Station tipStation && tipStation.Index >= 0 && tipStation.Index < projection.Assignments.Count && tipStation.Eta == 1.0
            || selection is Selection.Points { Items.Count: 1 } tipPt && curves is not null && Find(curves, tipPt.Items[0]) is { Curve: "leading" or "trailing", Role: PointRole.TipEnd or PointRole.TipHandle };
        if (showTipGroup)
            groups.Add(TipGroup(projection, estimates, plan, curves, context.NotChecked, context.TipCorners));
        var banner = context.NotChecked && selection is Selection.Points
            ? new RowMessage(PropertyCopy.NotChecked, MessageKind.Warning) : null;
        var (wing, availability) = Wing(projection, estimates, mode, context);
        return new PropertiesModel(identity, groups, wing, banner, AvailabilityStatus: availability);
    }

    public static PropertiesModel Build(
        Selection selection,
        AuthoredProjection? projection,
        WingEstimates? estimates,
        Mode mode) => Build(selection, projection, estimates, (ShellMode)mode);

    public static PointView? Find(PlanformView plan, PointRef reference) => Find(curve => Rail(plan, curve), reference);

    /// <summary>The point a reference names, on any of the five curves.</summary>
    public static PointView? Find(Func<string, CurveView?> curves, PointRef reference)
    {
        ArgumentNullException.ThrowIfNull(curves);
        ArgumentNullException.ThrowIfNull(reference);
        return curves(reference.Curve)?.Points.FirstOrDefault(point => point.Id == reference.VertexId);
    }

    public static CurveView? Rail(PlanformView plan, string curve) => curve switch
    {
        "leading" => plan.Leading,
        "trailing" => plan.Trailing,
        _ => null
    };

    public static bool IsHandle(PointView point) =>
        point.Role is PointRole.RootHandle or PointRole.TipHandle or PointRole.AnchorHandle;

    /// <summary>
    /// A handle's direction from its anchor: the angle from the span axis (+ aft on the rails, + up on Dihedral) and the
    /// length. Oriented root → tip for both handles, so the two handles of a Smooth anchor read one angle (§3.6).
    /// </summary>
    public static (double AngleDegrees, double LengthMeters) HandleGeometry(PointView handle, PointView anchor)
    {
        double span = handle.SpanMeters - anchor.SpanMeters;
        double aft = handle.Ordinate - anchor.Ordinate;
        if (handle.Index < anchor.Index) { span = -span; aft = -aft; }
        return (Math.Atan2(aft, span) * DegreesPerRadian, Math.Sqrt(span * span + aft * aft));
    }

    /// <summary>The inverse of <see cref="HandleGeometry"/>: where a handle typed by angle and length sits (Dihedral).</summary>
    public static (double SpanMeters, double Ordinate) HandleAt(PointView handle, PointView anchor, double angleDegrees, double lengthMeters)
    {
        double side = handle.Index < anchor.Index ? -1 : 1;
        var (sin, cos) = double.SinCosPi(angleDegrees / 180);   // half-turn trigonometry: a handle direction, not a placement
        return (anchor.SpanMeters + side * lengthMeters * cos, anchor.Ordinate + side * lengthMeters * sin);
    }

    /// <summary>The value a point or handle field shows now, in the field's unit; null when its point is gone.</summary>
    public static double? ReadValue(PropertyRow row, Func<string, CurveView?> curves)
    {
        ArgumentNullException.ThrowIfNull(row);
        if (row.Target is not { } target || Find(curves, target) is not { } point) return null;
        switch (row.Axis)
        {
            case RowAxis.Span: return point.SpanMeters * FieldScale[UnitFamily.Length];
            case RowAxis.Value: return point.Ordinate * FieldScale[row.Family];
        }
        if (point.AnchorId is null || curves(point.Curve)?.Points.FirstOrDefault(item => item.Id == point.AnchorId) is not { } anchor)
            return null;
        var (angle, length) = HandleGeometry(point, anchor);
        return row.Axis == RowAxis.Angle ? angle : length * FieldScale[UnitFamily.Length];
    }

    /// <summary>
    /// Where a typed field value puts its point: a span or value replaces that coordinate; a handle's angle or length goes
    /// through Core's rail handle target on the rails (it keeps Core's ordering clamp) and through
    /// <see cref="HandleAt"/> on Dihedral. Core clamps the result again when the gesture applies it.
    /// </summary>
    public static (double SpanMeters, double Ordinate) Destination(PropertyRow row, PointView point, double fieldValue,
        Func<string, CurveView?> curves, PlanformView? plan)
    {
        ArgumentNullException.ThrowIfNull(row);
        ArgumentNullException.ThrowIfNull(point);
        switch (row.Axis)
        {
            case RowAxis.Span: return (fieldValue / FieldScale[UnitFamily.Length], point.Ordinate);
            case RowAxis.Value: return (point.SpanMeters, fieldValue / FieldScale[row.Family]);
        }
        var anchor = curves(point.Curve)!.Points.First(item => item.Id == point.AnchorId);
        var (angle, length) = HandleGeometry(point, anchor);
        double typedAngle = row.Axis == RowAxis.Angle ? fieldValue : angle;
        double typedLength = row.Axis == RowAxis.Length ? fieldValue / FieldScale[UnitFamily.Length] : length;
        if (plan is not null && Rail(plan, point.Curve) is not null)
        {
            var reached = CfdWorkbench.Core.Planform.HandleTarget(plan, point.Curve, point.Id, typedAngle, typedLength);
            return (reached.SpanMeters, reached.Ordinate);
        }
        return HandleAt(point, anchor, typedAngle, typedLength);
    }

    /// <summary>The positive sense of a handle angle on the row's curve: "aft" on the rails, "up" on Dihedral.</summary>
    public static string AngleSense(PropertyRow row) =>
        row.Target is { } target && Curves.TryGetValue(target.Curve, out var curve) ? curve.AngleSense : "aft";

    public static string RoleText(PointRole role) => role switch
    {
        PointRole.RootEnd => "Root end",
        PointRole.TipEnd => "Tip end",
        PointRole.RootHandle => "Root handle",
        PointRole.TipHandle => "Tip handle",
        PointRole.AnchorHandle => "Handle",
        PointRole.Anchor => "Anchor point",
        _ => "Control point"
    };

    // ---------------- selections ----------------

    private static SelectionIdentity FoilRows(AuthoredProjection projection, List<PropertyGroup> groups)
    {
        string name = projection.Name ?? "Unnamed";
        groups.Add(new PropertyGroup("foil", "Foil", $"{projection.Assignments.Count} stations", true,
        [
            Prose("f:name", "Name", name),
            Count("f:stations", "Stations", projection.Assignments.Count.ToString(CultureInfo.InvariantCulture))
        ], [new RowMessage(PropertyCopy.FoilNote, MessageKind.Info)]));
        return new SelectionIdentity(IdentityGlyph.Foil, name, "Foil · nothing selected");
    }

    /// <summary>
    /// The Tip group (docs/specs/rounded-wing-tips.md B1): Corner shape, the two corner radii (editable under Sharp and Rounded
    /// corners, so one typed value rounds a sharp wing with no prerequisite row: the PREREQ-MODE-HIDES-EDIT control), the
    /// read-only blend, corner-chord and flat readouts, the 4.2 tangent rows only on an edge that already has a vertical tip
    /// tangent, then the 3D cap rows. <paramref name="corners"/> is null while the revision's facts are computed: the radii are
    /// then read from the plan and the readouts are Unavailable, never a stale number.
    /// </summary>
    private static PropertyGroup TipGroup(AuthoredProjection projection, WingEstimates? estimates, PlanformView? plan,
        Func<string, CurveView?>? curves, bool readOnly, TipCornerState? corners)
    {
        var leading = plan?.Leading ?? curves?.Invoke("leading");
        var trailing = plan?.Trailing ?? curves?.Invoke("trailing");
        bool leVertical = IsVerticalTipRail(leading);
        bool teVertical = IsVerticalTipRail(trailing);
        bool rounded = string.Equals(projection.Tip, "rounded", StringComparison.Ordinal);
        double capRatio = projection.TipCapRatio ?? TipCapMath.DefaultCapRatio;
        string shape = corners?.Shape ?? (leading?.Corner is not null || trailing?.Corner is not null ? "radius" : "sharp");

        var rows = new List<PropertyRow>
        {
            CornerShapeRow(shape, readOnly || leVertical && teVertical),
            CornerRadiusRow("tip:le-corner", TipCopy.LeCornerLabel, corners?.LeadingRadiusMeters ?? leading?.Corner?.RadiusMeters ?? 0,
                corners?.LeadingMaxRadiusMeters, shape, leVertical, readOnly),
            CornerRadiusRow("tip:te-corner", TipCopy.TeCornerLabel, corners?.TrailingRadiusMeters ?? trailing?.Corner?.RadiusMeters ?? 0,
                corners?.TrailingMaxRadiusMeters, shape, teVertical, readOnly)
        };
        if (leVertical)
        {
            rows.Add(TipTangentRow("tip:le-tangent", TipCopy.LeTangentLabel, readOnly));
            rows.Add(TipRadiusRow("tip:le-radius", TipCopy.LeRadiusLabel, SafeTipRadiusMeters(leading!), readOnly));
        }
        if (teVertical)
        {
            rows.Add(TipTangentRow("tip:te-tangent", TipCopy.TeTangentLabel, readOnly));
            rows.Add(TipRadiusRow("tip:te-radius", TipCopy.TeRadiusLabel, SafeTipRadiusMeters(trailing!), readOnly));
        }
        rows.Add(Length("tip:le-blend", TipCopy.LeBlendLabel, corners?.LeadingBlendMeters ?? double.NaN));
        rows.Add(Length("tip:te-blend", TipCopy.TeBlendLabel, corners?.TrailingBlendMeters ?? double.NaN));
        // The corner chord is the authored rails' tip ends, so it is known before the corner facts land.
        static double AuthoredCornerChord(CurveView? le, CurveView? te) =>
            le is { Points.Count: > 0 } && te is { Points.Count: > 0 } ? te.Points[^1].Ordinate - le.Points[^1].Ordinate : double.NaN;
        // Ruling 280: the corner chord is the authored corner span, typed here; the Wing group's Tip chord is the flat edge.
        rows.Add(readOnly
            ? Length("tip:corner-chord", TipCopy.CornerChordLabel, corners?.CornerChordMeters ?? AuthoredCornerChord(leading, trailing), locked: true)
            : LengthInput("tip:corner-chord", TipCopy.CornerChordLabel, corners?.CornerChordMeters ?? AuthoredCornerChord(leading, trailing), "Corner chord in millimetres", null, nudge: false) with { MustBePositive = true });
        rows.Add(Length("tip:flat", TipCopy.FlatLabel, corners?.FlatTipEdgeMeters ?? double.NaN) with
        {
            Description = corners is null ? null : shape == "round" ? TipCopy.KeepsMinimum(corners.MinimumMeters) : TipCopy.FlatMinimum(corners.MinimumMeters),
            DescriptionAlwaysVisible = corners is not null
        });
        rows.Add(TipCapRow(rounded, readOnly));
        if (rounded)
        {
            rows.Add(readOnly
                ? Count("tip:cap-ratio", TipCopy.CapRatioLabel, Quantity.Typed(capRatio)) with { State = RowState.Locked }
                : new PropertyRow
                {
                    Key = "tip:cap-ratio",
                    Label = TipCopy.CapRatioLabel,
                    Kind = RowKind.Input,
                    Unit = null,
                    Family = UnitFamily.None,
                    Dimensionless = true,
                    Value = Quantity.Typed(capRatio),
                    Description = TipCopy.CapRatioHelp,
                    DescriptionAlwaysVisible = true,
                    AutomationName = $"{TipCopy.CapRatioLabel}, 0.25 to 2.00",
                    MustBePositive = true
                });
            double projSpanMeters = estimates?.SpanMeters ?? (projection.HalfSpanMeters ?? 0) * 2.0;
            double overallSpanMeters = estimates?.OverallSpanMeters ?? projSpanMeters;
            rows.Add(Length("tip:overall-span", TipCopy.OverallSpanLabel, overallSpanMeters) with
            {
                Description = TipCopy.DualSpanDisclosure(projSpanMeters * 1000.0, overallSpanMeters * 1000.0),
                DescriptionAlwaysVisible = true
            });
        }
        string cornerSummary = leVertical || teVertical ? TipCopy.TangentVertical : ShapeText(shape);
        string capSummary = rounded ? $"{TipCopy.CapRounded} ({Quantity.Typed(capRatio)})" : TipCopy.CapFlat;
        return new PropertyGroup("tip", TipCopy.GroupHeading, $"{cornerSummary} · {capSummary}", true, rows, []);
    }

    /// <summary>
    /// <paramref name="shown"/> with only its Tip group rebuilt for corner facts that landed after the bind (the controller's
    /// TipCornersChanged), from the bind's own inputs: nothing else is recomputed and nothing is read through the session, so a
    /// late landing records no document event. Null when the model has no Tip group or the bind had no plan.
    /// </summary>
    public static PropertiesModel? WithTipCorners(PropertiesModel shown, AuthoredProjection projection, WingEstimates? estimates,
        PropertiesContext context, TipCornerState corners)
    {
        if (context.Plan is not { } plan || !shown.Groups.Any(group => group.Id == "tip")) return null;
        var tip = TipGroup(projection, estimates, plan, null, context.NotChecked, corners);
        return shown with { Groups = shown.Groups.Select(group => group.Id == "tip" ? tip : group).ToArray() };
    }

    private static string ShapeText(string shape) => shape switch
    {
        "round" => TipCopy.ShapeRound,
        "radius" => TipCopy.ShapeRounded,
        _ => TipCopy.ShapeSharp
    };

    private static PropertyRow CornerShapeRow(string shape, bool readOnly) => readOnly
        ? Prose("tip:corner-shape", TipCopy.CornerShapeLabel, ShapeText(shape)) with { State = RowState.Locked }
        : new PropertyRow
        {
            Key = "tip:corner-shape",
            Label = TipCopy.CornerShapeLabel,
            Kind = RowKind.Choice,
            Value = shape,
            Options = [new RowOption("sharp", TipCopy.ShapeSharp), new RowOption("radius", TipCopy.ShapeRounded), new RowOption("round", TipCopy.ShapeRound)],
            AutomationName = TipCopy.CornerShapeLabel
        };

    /// <summary>
    /// A corner radius: an input under Sharp and Rounded corners with its limit note (0.01 mm), read-only "Set by Round tip"
    /// under Round tip, read-only with RTIP2-COPY-08 on an edge that uses the 4.2 vertical tip tangent.
    /// </summary>
    private static PropertyRow CornerRadiusRow(string key, string label, double radiusMeters, double? maxMeters, string shape,
        bool legacy, bool readOnly)
    {
        string? locked = legacy ? TipCopy.LegacyTangent : shape == "round" ? TipCopy.SetByRoundTip : null;
        if (locked is not null || readOnly)
            return Length(key, label, radiusMeters, locked: true) with
            {
                HelperText = locked,
                Message = locked is null ? null : new RowMessage(locked, MessageKind.Reason)
            };
        return LengthInput(key, label, radiusMeters, $"{label} in millimetres", null, nudge: true) with
        {
            Description = TipCopy.CornerRadiusHelp,
            Message = maxMeters is { } max ? new RowMessage(TipCopy.MaxHere(max), MessageKind.Info) : null
        };
    }

    private static bool IsVerticalTipRail(CurveView? rail) =>
        rail is { Points.Count: >= 4 } && rail.Points[^1].Kind == TangentKind.Vertical && rail.Points[^2].Eta == 1.0;

    private static double SafeTipRadiusMeters(CurveView rail)
    {
        try { return CfdWorkbench.Core.Planform.TipRadiusMeters(rail); }
        catch (InvalidOperationException) { return double.NaN; }
    }

    /// <summary>A 4.2 tip tangent row, shown only on an edge whose tip tangent is already vertical (so it can be set to Free).</summary>
    private static PropertyRow TipTangentRow(string key, string label, bool readOnly) => readOnly
        ? Prose(key, label, TipCopy.TangentVertical) with { State = RowState.Locked }
        : new PropertyRow
        {
            Key = key,
            Label = label,
            Kind = RowKind.Choice,
            Value = "vertical",
            Options = [new RowOption("free", TipCopy.TangentFree), new RowOption("vertical", TipCopy.TangentVertical)],
            AutomationName = label
        };

    private static PropertyRow TipRadiusRow(string key, string label, double radiusMeters, bool readOnly) => readOnly
        ? Length(key, label, radiusMeters, locked: true)
        : LengthInput(key, label, radiusMeters, $"{label} in millimetres", null, nudge: false) with { MustBePositive = true };

    private static PropertyRow TipCapRow(bool rounded, bool readOnly) => readOnly
        ? Prose("tip:cap", TipCopy.CapLabel, rounded ? TipCopy.CapRounded : TipCopy.CapFlat) with { State = RowState.Locked }
        : new PropertyRow
        {
            Key = "tip:cap",
            Label = TipCopy.CapLabel,
            Kind = RowKind.Choice,
            Value = rounded ? "rounded" : "open",
            Options = [new RowOption("open", TipCopy.CapFlat), new RowOption("rounded", TipCopy.CapRounded)],
            AutomationName = TipCopy.CapLabel
        };

    public const string PromoteLabel = "Promote";                       // the slice's verb
    public const string RemoveLabel = "Remove station";                 // S1-COPY-18
    public const string DerivedViewNote = "Derived view — not saved";    // S1-COPY-19
    public const string FlyoutApply = "Apply";
    public const string FlyoutCancel = "Cancel";

    private static PropertyRow Action(string key, string label, string? disabledReason) => new()
    {
        Key = key, Label = "", Kind = RowKind.Action, Value = label, AutomationName = label,
        State = disabledReason is null ? RowState.Normal : RowState.Unavailable,
        Description = disabledReason, DescriptionAlwaysVisible = disabledReason is not null
    };

    /// <summary>The open flyout as a group: the measured line under the title, then Apply (disabled above 10 µm, with its reason) and Cancel.</summary>
    private static PropertyGroup FlyoutGroup(WorkbenchController.StationFlyout flyout)
    {
        // Match has no limit to be within or above (Ruling 262 DF-Q2): its result row says it is a measurement.
        string result = flyout.Checking ? WorkbenchController.CheckingCopy
            : flyout.Kind == WorkbenchController.StationFlyoutKind.Match ? WorkbenchController.MeasuredLabel
            : flyout.ApplyEnabled ? WorkbenchController.WithinLimit : WorkbenchController.AboveLimit;
        var line = Prose("fly:line", WorkbenchController.CheckLabel, result) with
        {
            Description = flyout.Line, DescriptionAlwaysVisible = true
        };
        // A Match refusal that measured nothing (SF2 repair N3) has no result row: Apply's disabled reason carries the refusal wording.
        var rows = new List<PropertyRow>();
        if (flyout.Measured || flyout.Checking) rows.Add(line);
        rows.Add(Action("fly:apply", FlyoutApply, flyout.Checking ? WorkbenchController.CheckingCopy : flyout.ApplyReason));
        if (flyout.MatchOffered && !flyout.Checking) rows.Add(Action("fly:match", WorkbenchController.MatchLabel, null));   // the Remove flyout's secondary action
        rows.Add(Action("fly:cancel", FlyoutCancel, null));
        return new PropertyGroup("fly", flyout.Title, "", true, rows, []);
    }

    /// <summary>The inspection slice (S1-COPY-1, -19): a derived view, with Promote; the approximate-promotion flyout when one is open.</summary>
    private static SelectionIdentity SliceRows(Selection.Slice slice, PlanformView plan, Func<double, StationFrame?>? frame,
        StationPanelState? state, List<PropertyGroup> groups)
    {
        double span = slice.Eta * plan.HalfSpanMeters;
        var rows = new List<PropertyRow>
        {
            Prose("sl:eta", "η", string.Create(CultureInfo.InvariantCulture, $"{slice.Eta * 100:F1} %")),
            Prose("sl:from", "From root", string.Create(CultureInfo.InvariantCulture, $"{span * 1000:F1} mm"))
        };
        if (frame?.Invoke(slice.Eta) is { } placed)
        {
            rows.Add(Prose("sl:chord", "Chord", string.Create(CultureInfo.InvariantCulture, $"{placed.ChordMeters * 1000:F1} mm")));
            rows.Add(Prose("sl:tc", "t/c", string.Create(CultureInfo.InvariantCulture, $"{placed.ThicknessRatio * 100:F1} %")));
            rows.Add(Prose("sl:twist", "Twist", string.Create(CultureInfo.InvariantCulture, $"{placed.TwistDegrees:F2}°")));
        }
        rows.Add(Prose("sl:note", "", DerivedViewNote));
        string? reason = state?.Checking == true ? WorkbenchController.CheckingCopy : state?.AddReason;
        rows.Add(Action("sl:promote", state?.Checking == true ? WorkbenchController.CheckingCopy : PromoteLabel, reason));
        groups.Add(new PropertyGroup("slice", "Inspection slice", "", true, rows, []));
        if (state?.Flyout is { Kind: WorkbenchController.StationFlyoutKind.Promote } flyout) groups.Add(FlyoutGroup(flyout));
        return new SelectionIdentity(IdentityGlyph.Station, "Inspection slice", DerivedViewNote);
    }

    private static SelectionIdentity StationRows(Selection.Station station, AuthoredProjection projection, PlanformView? plan,
        Func<double, StationFrame?>? frame, Func<int, string>? stationSource, List<PropertyGroup> groups, StationPanelState? state = null)
    {
        var assignment = projection.Assignments[station.Index];
        var rows = new List<PropertyRow>
        {
            Length("s:from", "From root", assignment.SpanMeters, locked: true),
            Count("s:eta", "η", Quantity.Eta(station.Eta))
        };
        if (plan is not null)
        {
            double chord = CfdWorkbench.Core.Planform.Probe(plan, station.Eta).ChordMeters;
            // DR-UID-1: a station chord at the root or tip is the typed dimension; between them it is derived.
            rows.Add(station.Eta is 0 or 1
                ? Length("s:chord", "Chord", chord)
                : Estimate("s:chord", "Chord", Quantity.DerivedLength(chord), "mm", double.IsFinite(chord)));
        }
        // F-12: the placed t/c at the station, pointwise from Placement.Frame (a non-constant t/c is no longer refused).
        if (frame?.Invoke(station.Eta) is { } placed)
            rows.Add(new PropertyRow
            {
                Key = "s:tc", Label = "t/c", Kind = RowKind.Fact, Unit = "%", Family = UnitFamily.Percent,
                Value = Quantity.PlacedPercent(placed.ThicknessRatio * FieldScale[UnitFamily.Percent])
            });
        rows.Add(Prose("s:section", "Section", assignment.ProfileName));
        if (stationSource is not null) rows.Add(Prose("s:source", "Source", stationSource(station.Index)));
        // CAD-20 / COPY-172: the Station group ends with the link that opens the section editor.
        // CAD-02 / CAD-09: Remove station sits in the station's panel (DESIGN.md:299), disabled with its reason (root, tip, a draft).
        if (state is not null) rows.Add(Action("stn:remove", RemoveLabel, state.RemoveReason));
        if (state is not null) rows.Add(Action("stn:match", WorkbenchController.MatchLabel, state.MatchReason));
        rows.Add(new PropertyRow { Key = "s:edit", Label = "", Kind = RowKind.Action, Value = EditSection, AutomationName = EditSection });
        groups.Add(new PropertyGroup("stn", "Station", assignment.ProfileName, true, rows, []));
        if (state?.Flyout is { Kind: WorkbenchController.StationFlyoutKind.Remove or WorkbenchController.StationFlyoutKind.Match } flyout && flyout.Index == station.Index) groups.Add(FlyoutGroup(flyout));
        string title = StationNames.Heading(station.Index, station.Eta);
        return new SelectionIdentity(IdentityGlyph.Station, title, $"Station {station.Index + 1} of {projection.Assignments.Count}");
    }

    private static SelectionIdentity SeveralRows(Selection.Points points, Func<string, CurveView?> curves, List<PropertyGroup> groups,
        GroupValueMode mode, string? hold)
    {
        var found = points.Items.Select(item => Find(curves, item)).OfType<PointView>().ToArray();
        var roles = found.Select(point => RoleText(point.Role)).Distinct().ToArray();
        string type = roles.Length == 1 ? roles[0] : "Mixed";
        var names = found.Select(point => point.Curve).Distinct().ToArray();
        var shared = names.Length == 1 && Curves.TryGetValue(names[0], out var one) ? one : Curves["trailing"];
        var typeRow = Prose("p:type", "Type", type) with { State = type == "Mixed" ? RowState.Mixed : RowState.Normal };
        if (names.Length == 1 && found.Length == points.Items.Count)
            groups.Add(new PropertyGroup("pos", "Point", hold ?? "Mixed", true, GroupRows(typeRow, found, shared, names[0], mode),
                hold is null ? [] : [new RowMessage(hold, MessageKind.Info)]));   // design §3.3: the applied move and binding point, in the inspector
        else
            groups.Add(new PropertyGroup("pos", "Point", "Mixed", true,
            [
                typeRow,
                Mixed("p:from", "From root", "mm", UnitFamily.Length),
                Mixed("p:aft", shared.ValueLabel, shared.ValueUnit, shared.ValueFamily)
            ], [new RowMessage(PropertyCopy.SelectOne, MessageKind.Reason)]));
        string crumb = names.Length == 1
            ? $"{Curves[names[0]].Name} · points {Join(found.Select(point => (point.Index + 1).ToString(CultureInfo.InvariantCulture)))}"
            : Join(names.Select(curve => Curves.TryGetValue(curve, out var rows) ? rows.Name : curve));
        return new SelectionIdentity(IdentityGlyph.Several, $"{points.Items.Count} points", crumb);
    }

    /// <summary>
    /// Design group-move §3.6, Rulings 111 and 116: the Point rows of two or more points on one curve. From root is Move by only;
    /// the value row is Set to or Move by. A shared value is equal at the displayed precision (finding 11); a range shows the
    /// same two decimals. Move by shows 0 and re-reads the shared value in its note.
    /// </summary>
    private static List<PropertyRow> GroupRows(PropertyRow typeRow, PointView[] found, CurveRows curve, string curveName, GroupValueMode mode)
    {
        double scale = FieldScale[curve.ValueFamily];
        var target = new PointRef(found[0].Curve, found[0].Id);
        string[] values = found.Select(point => Quantity.Typed(point.Ordinate * scale)).ToArray();
        bool same = values.Distinct().Count() == 1;
        string valueRange = "Range " + Quantity.Typed(found.Min(point => point.Ordinate) * scale) + " to " +
            Quantity.WithUnit(Quantity.Typed(found.Max(point => point.Ordinate) * scale), curve.ValueUnit) + ".";
        string spanRange = "Range " + Quantity.TypedLength(found.Min(point => point.SpanMeters)) + " to " +
            Quantity.WithUnit(Quantity.TypedLength(found.Max(point => point.SpanMeters)), "mm") + ".";
        string note = curveName == "thickness" ? " Percent of each point's local chord." : "";
        bool setTo = mode == GroupValueMode.SetTo;
        string valueNote = setTo
            ? (same ? "" : valueRange) + note
            : (same ? "Now " + Quantity.WithUnit(values[0], curve.ValueUnit) + "." : "Now Mixed. " + valueRange) + note;
        return
        [
            typeRow,
            new PropertyRow
            {
                Key = "p:from", Label = "From root", Kind = RowKind.Input, Unit = "mm", Family = UnitFamily.Length, Value = "0", Placeholder = "0",
                AutomationName = "From root, move all points by", Target = target, Axis = RowAxis.Span, Group = true,
                EntryMode = GroupValueMode.MoveBy, Description = spanRange + " " + GroupCopy.SetToNotOffered, DescriptionAlwaysVisible = true
            },
            new PropertyRow
            {
                Key = "p:aft", Label = curve.ValueLabel, Kind = RowKind.Input, Unit = curve.ValueUnit, Family = curve.ValueFamily,
                Value = setTo ? (same ? values[0] : "") : "0", Placeholder = setTo && !same ? "Mixed" : "0",
                AutomationName = curve.ValueLabel + (setTo ? ", set all points to" : ", move all points by"), Target = target,
                Axis = RowAxis.Value, Group = true, EntryMode = mode, Description = valueNote.Length > 0 ? valueNote.Trim() : null,
                DescriptionAlwaysVisible = true
            }
        ];
    }

    private static SelectionIdentity PointRows(PointView point, CurveView rail, bool readOnly, List<PropertyGroup> groups)
    {
        var curve = Curves[point.Curve];
        if (IsHandle(point)) return HandleRows(point, rail, curve, readOnly, groups);

        bool named = point.Role is not (PointRole.Control or PointRole.Anchor);
        var rows = new List<PropertyRow>
        {
            named || readOnly ? Prose("p:type", "Type", RoleText(point.Role)) with { State = RowState.Locked } : TypeRow(point, curve)
        };
        bool spanFree = !readOnly && point.Freedom is PointFreedom.Free or PointFreedom.SpanOnly;
        bool valueFree = !readOnly && point.Freedom is PointFreedom.Free or PointFreedom.ValueOnly;
        var target = new PointRef(point.Curve, point.Id);
        rows.Add(spanFree
            ? LengthInput("p:from", "From root", point.SpanMeters, "From root, position along the span in millimetres", target, nudge: true)
                with { Axis = RowAxis.Span }
            : Length("p:from", "From root", point.SpanMeters, locked: true));
        rows.Add(Count("p:eta", "η", Quantity.Eta(point.Eta)));
        bool teRoot = point.Curve == "trailing" && point.Role == PointRole.RootEnd;
        rows.Add(valueFree
            ? ValueInput("p:aft", curve.ValueLabel, point.Ordinate, curve, ValueName(curve), target)
                with { Description = teRoot ? PropertyCopy.RootChordAuthority : null, DescriptionAlwaysVisible = teRoot }
            : ValueFact("p:aft", curve.ValueLabel, point.Ordinate, curve, locked: true));
        var notes = new List<RowMessage>();
        bool mirrored = point.Locks.Contains("root_mirror");
        string? lockNote = point.Role == PointRole.RootEnd && point.Curve == "leading" ? PropertyCopy.LeadingRootFixed
            : point.Role == PointRole.RootEnd && point.Curve == "dihedral" && point.Freedom == PointFreedom.Fixed ? PropertyCopy.LockedDihedralRoot
            : teRoot && mirrored ? PropertyCopy.TrailingRoot
            : point.Role == PointRole.RootEnd && mirrored && point.Curve is "twist" or "thickness" ? PropertyCopy.CoupledRoot
            : point.Role == PointRole.TipEnd && point.Freedom == PointFreedom.ValueOnly
                ? curve.HandlesByAngle && curve.Noun == "rail" ? PropertyCopy.TipEndMoves : $"At the tip; only its {ValueNoun(curve)} changes."
            : point.Freedom == PointFreedom.Fixed ? "Fixed."
            : null;
        if (lockNote is not null) notes.Add(new RowMessage(lockNote, MessageKind.Reason));
        string summary = point.Freedom == PointFreedom.Fixed ? "fixed"
            : $"{Quantity.TypedLength(point.SpanMeters)} mm, {Quantity.WithUnit(Value(point.Ordinate, curve), curve.ValueUnit)}";
        groups.Add(new PropertyGroup("pos", "Point", summary, true, Lock(rows, notes), notes));

        if (TangentGroup(point, rail, curve, readOnly) is { } tangent) groups.Add(tangent);
        groups.Add(RailGroup(rail, curve));

        string where = point.Role switch
        {
            PointRole.RootEnd => $"{curve.Name} · root end",
            PointRole.TipEnd => $"{curve.Name} · tip end",
            _ => $"{curve.Name} · point {point.Index + 1} of {rail.Points.Count}"
        };
        var glyph = point.Role switch
        {
            PointRole.RootEnd or PointRole.TipEnd => IdentityGlyph.End,
            PointRole.Anchor => IdentityGlyph.Anchor,
            _ => IdentityGlyph.Control
        };
        string? crumb = point.Role switch
        {
            PointRole.RootEnd => "Anchor · root end",
            PointRole.TipEnd => "Anchor · tip end",
            _ => null
        };
        return new SelectionIdentity(glyph, where, crumb);
    }

    private static PropertyGroup? TangentGroup(PointView point, CurveView rail, CurveRows curve, bool readOnly)
    {
        var handles = rail.Points.Where(item => item.AnchorId == point.Id).OrderBy(item => item.Index).ToArray();
        var lead = curve.HandlesByAngle ? new RowMessage(AngleReference(curve), MessageKind.Info) : null;
        if (point.Role == PointRole.Anchor && point.Kind is { } kind)
        {
            var rows = new List<PropertyRow> { KindRow(point, kind, "Tangent kind", readOnly) };
            if (!readOnly) rows.AddRange(curve.HandlesByAngle ? AnchorHandleRows(point, handles, kind, curve) : ChannelHandleRows(point, handles, curve));
            var notes = !curve.HandlesByAngle && kind == TangentKind.Smooth
                ? new List<RowMessage> { new(PropertyCopy.SmoothChannel(ValueNoun(curve)), MessageKind.Info) } : [];
            return new PropertyGroup("tan", "Tangent", kind.ToString(), true, rows, notes, Lead: lead, Continues: true);
        }
        if (point.Role is not (PointRole.RootEnd or PointRole.TipEnd) || handles.Length != 1) return null;
        var handle = handles[0];
        var (angle, length) = HandleGeometry(handle, point);
        var target = new PointRef(handle.Curve, handle.Id);
        string title = point.Role == PointRole.TipEnd ? "Tip handle" : "Root handle";
        if (!curve.HandlesByAngle)
        {
            // Twist and t/c: the end's handle is typed by From root and value, as a point (§3.6).
            var endRows = new List<PropertyRow>
            {
                SpanRow("h:from", "From root", handle, readOnly, $"From root of the {title.ToLowerInvariant()}, in millimetres"),
                ValueRow("h:value", curve.ValueLabel, handle, curve, readOnly, $"{curve.ValueLabel} of the {title.ToLowerInvariant()}, {Speech.Unit(curve.ValueUnit)}")
            };
            var endNotes = point.Role == PointRole.RootEnd && point.Locks.Contains("root_mirror")
                ? new List<RowMessage> { new(PropertyCopy.CoupledRoot, MessageKind.Reason) } : [];
            return new PropertyGroup("tan", title,
                $"{Quantity.TypedLength(handle.SpanMeters)} mm, {Quantity.WithUnit(Value(handle.Ordinate, curve), curve.ValueUnit)}", true,
                Lock(endRows, endNotes), endNotes, Continues: true);
        }
        if (point.Role == PointRole.RootEnd && point.Locks.Contains("root_mirror"))
        {
            var mirrored = new List<PropertyRow> { Prose("t:kind", "Kind", "Square to the centre line") with { State = RowState.Locked } };
            if (!readOnly && handle.Freedom != PointFreedom.Fixed)
                mirrored.Add(LengthInput("h:length", "Handle length", length, "Handle length in millimetres", target, nudge: true)
                    with { MustBePositive = true, Axis = RowAxis.Length });
            return new PropertyGroup("tan", "Tangent", "root mirror", true, mirrored,
                [new RowMessage(PropertyCopy.RootMirrorHandle, MessageKind.Reason)], Continues: true);
        }
        if (point.Role == PointRole.TipEnd && point.Kind == TangentKind.Vertical)
        {
            var tipNotes = new List<RowMessage> { new(TipCopy.VerticalTipHandleNote, MessageKind.Reason) };
            var tipRows = new List<PropertyRow>
            {
                AngleFact("h:angle", curve.AngleLabel, angle) with { State = RowState.Locked },
                !readOnly && handle.Freedom != PointFreedom.Fixed
                    ? LengthInput("h:length", "Length", length, "Length of the tip handle, in millimetres", target, nudge: true)
                        with { MustBePositive = true, Axis = RowAxis.Length }
                    : Length("h:length", "Length", length, locked: true)
            };
            return new PropertyGroup("tan", title, $"{Quantity.PlacedAngle(angle)}°, {Quantity.TypedLength(length)} mm", true,
                Lock(tipRows, tipNotes), tipNotes, Continues: true);
        }
        string which = point.Role == PointRole.TipEnd ? "the tip handle" : "the root handle";
        var angleRows = readOnly
            ? new List<PropertyRow> { AngleFact("h:angle", curve.AngleLabel, angle), Length("h:length", "Length", length) }
            :
            [
                AngleInput("h:angle", curve.AngleLabel, angle, $"Angle of {which}, in degrees", target),
                LengthInput("h:length", "Length", length, $"Length of {which}, in millimetres", target, nudge: true)
                    with { MustBePositive = true, Axis = RowAxis.Length }
            ];
        return new PropertyGroup("tan", title, $"{Quantity.PlacedAngle(angle)}°, {Quantity.TypedLength(length)} mm", true, angleRows, [],
            Lead: lead, Continues: true);
    }

    private static IEnumerable<PropertyRow> AnchorHandleRows(PointView anchor, PointView[] handles, TangentKind kind, CurveRows curve)
    {
        var root = handles.FirstOrDefault(item => item.Index < anchor.Index);
        var tip = handles.FirstOrDefault(item => item.Index > anchor.Index);
        if (root is null || tip is null) yield break;
        var (rootAngle, rootLength) = HandleGeometry(root, anchor);
        var (tipAngle, tipLength) = HandleGeometry(tip, anchor);
        var rootRef = new PointRef(root.Curve, root.Id);
        var tipRef = new PointRef(tip.Curve, tip.Id);
        // assume: under Smooth and Symmetric, Core keeps the other handle in line (Symmetric: equal) when one handle
        // moves (m12b-points §3 tangent rules). Not yet confirmed by a check: commit an Angle on a Smooth anchor and read
        // both handles (B2.1 in docs/reviews/property-grid-native.md). If false, "Angle, both handles" moves one handle only.
        switch (kind)
        {
            case TangentKind.Smooth:
                yield return AngleInput("h:angle", curve.AngleLabel, tipAngle, "Angle, both handles, in degrees", tipRef);
                yield return HandleLength("h:root-length", "To root", rootLength, "To root, handle length in millimetres", rootRef);
                yield return HandleLength("h:tip-length", "To tip", tipLength, "To tip, handle length in millimetres", tipRef);
                break;
            case TangentKind.Symmetric:
                yield return AngleInput("h:angle", curve.AngleLabel, tipAngle, "Angle, both handles, in degrees", tipRef);
                yield return HandleLength("h:length", "Length", tipLength, "Length, both handles, in millimetres", tipRef);
                break;
            default:
                yield return AngleInput("h:root-angle", curve.AngleLabel, rootAngle, "Angle of the handle toward the root, in degrees", rootRef)
                    with { Subhead = "Handle toward the root" };
                yield return HandleLength("h:root-length", "Length", rootLength, "Length of the handle toward the root, in millimetres", rootRef);
                yield return AngleInput("h:tip-angle", curve.AngleLabel, tipAngle, "Angle of the handle toward the tip, in degrees", tipRef)
                    with { Subhead = "Handle toward the tip" };
                yield return HandleLength("h:tip-length", "Length", tipLength, "Length of the handle toward the tip, in millimetres", tipRef);
                break;
        }
    }

    /// <summary>Twist and t/c (MC-17): each handle of an anchor by From root and value, whatever the kind.</summary>
    private static IEnumerable<PropertyRow> ChannelHandleRows(PointView anchor, PointView[] handles, CurveRows curve)
    {
        foreach (var (handle, side) in new[] { (handles.FirstOrDefault(item => item.Index < anchor.Index), "root"),
                     (handles.FirstOrDefault(item => item.Index > anchor.Index), "tip") })
        {
            if (handle is null) continue;
            string subject = $"the handle toward the {side}";
            yield return SpanRow($"h:{side}-from", "From root", handle, false, $"From root of {subject}, in millimetres")
                with { Subhead = $"Handle toward the {side}" };
            yield return ValueRow($"h:{side}-value", curve.ValueLabel, handle, curve, false, $"{curve.ValueLabel} of {subject}, {Speech.Unit(curve.ValueUnit)}");
        }
    }

    private static SelectionIdentity HandleRows(PointView handle, CurveView rail, CurveRows curve, bool readOnly, List<PropertyGroup> groups)
    {
        var anchor = rail.Points.First(item => item.Id == handle.AnchorId);
        var (angle, length) = HandleGeometry(handle, anchor);
        var target = new PointRef(handle.Curve, handle.Id);
        bool mirror = handle.Role == PointRole.RootHandle && handle.Freedom == PointFreedom.SpanOnly;
        bool verticalTip = handle.Role == PointRole.TipHandle && anchor.Kind == TangentKind.Vertical;
        var notes = new List<RowMessage>();
        if (mirror)
        {
            notes.Add(new RowMessage(PropertyCopy.RootHandleMoves, MessageKind.Reason));
            if (curve.HandlesByAngle) notes.Add(new RowMessage(PropertyCopy.RootMirrorHandle, MessageKind.Reason));
        }
        if (verticalTip)
            notes.Add(new RowMessage(TipCopy.VerticalTipHandleNote, MessageKind.Reason));
        List<PropertyRow> rows;
        string summary;
        if (curve.HandlesByAngle)
        {
            bool angleFree = !readOnly && !verticalTip && handle.Freedom is PointFreedom.Free or PointFreedom.ValueOnly;
            bool lengthFree = !readOnly && handle.Freedom != PointFreedom.Fixed;
            rows =
            [
                angleFree
                    ? AngleInput("h:angle", curve.AngleLabel, angle, $"Angle in degrees, from the span axis, positive {curve.AngleSense}", target)
                    : AngleFact("h:angle", curve.AngleLabel, angle) with { State = RowState.Locked },
                lengthFree
                    ? HandleLength("h:length", "Length", length, "Length in millimetres", target)
                    : Length("h:length", "Length", length, locked: true)
            ];
            summary = mirror ? $"{Quantity.TypedLength(length)} mm" : $"{Quantity.PlacedAngle(angle)}°, {Quantity.TypedLength(length)} mm";
        }
        else
        {
            // Twist and t/c: a handle is placed like a point, by From root and value (§3.6).
            rows =
            [
                SpanRow("p:from", "From root", handle, readOnly, "From root, position along the span in millimetres"),
                ValueRow("p:aft", curve.ValueLabel, handle, curve, readOnly, ValueName(curve))
            ];
            summary = $"{Quantity.TypedLength(handle.SpanMeters)} mm, {Quantity.WithUnit(Value(handle.Ordinate, curve), curve.ValueUnit)}";
        }
        groups.Add(new PropertyGroup("hdl", "Handle", summary, true, Lock(rows, notes), notes,
            Lead: mirror || verticalTip || !curve.HandlesByAngle ? null : new RowMessage(AngleReference(curve), MessageKind.Info)));

        string title;
        string crumb;
        if (handle.Role == PointRole.AnchorHandle && anchor.Kind is { } kind)
        {
            title = handle.Index > anchor.Index ? "Handle toward the tip" : "Handle toward the root";
            crumb = $"{curve.Name} · anchor point {anchor.Index + 1} of {rail.Points.Count}";
            // F-4: a handle shows, and edits, its parent anchor's tangent kind.
            groups.Add(new PropertyGroup("atan", $"Anchor point {anchor.Index + 1}", kind.ToString(), true,
                [KindRow(anchor, kind, $"Tangent kind of anchor point {anchor.Index + 1}", readOnly)],
                [new RowMessage(kind == TangentKind.Corner ? PropertyCopy.OtherHandleStays : PropertyCopy.KeepsThisHandle, MessageKind.Info)]));
        }
        else
        {
            title = RoleText(handle.Role);
            crumb = $"{curve.Name} · " + anchor.Role switch
            {
                PointRole.TipEnd => "tip end",
                PointRole.RootEnd => "root end",
                _ => $"point {anchor.Index + 1}"
            };
        }
        return new SelectionIdentity(IdentityGlyph.Handle, title, crumb, new PointRef(anchor.Curve, anchor.Id));
    }

    private static PropertyGroup RailGroup(CurveView rail, CurveRows curve)
    {
        int degree = rail.Knots.Count - rail.Points.Count - 1;
        string summary = $"{(degree == 3 ? "cubic" : $"degree {degree}")} · {rail.Points.Count} points ({rail.Ceiling} max)";
        return new PropertyGroup("rail", curve.Name, summary, true,
        [
            Count("r:degree", "Degree", degree == 3 ? "3 (cubic)" : degree.ToString(CultureInfo.InvariantCulture)),
            Count("r:points", "Points", $"{rail.Points.Count} of {rail.Ceiling} max"),
            new PropertyRow { Key = "r:rebuild", Label = "", Kind = RowKind.Action, Value = "Rebuild…",
                AutomationName = $"Rebuild {curve.Name}", Target = new PointRef(rail.Points[0].Curve, rail.Points[0].Id) }
        ], []);
    }

    private static string AngleReference(CurveRows curve) =>
        curve.AngleSense == "up" ? PropertyCopy.DihedralAngleReference : PropertyCopy.AngleReference;

    /// <summary>The value's name in running text: "aft", "height", "twist", "t/c".</summary>
    private static string ValueNoun(CurveRows curve) => curve.ValueLabel == "t/c" ? "t/c" : curve.ValueLabel.ToLowerInvariant();

    private static string ValueName(CurveRows curve) => curve.ValueFamily == UnitFamily.Length && curve.Noun == "rail"
        ? $"{curve.ValueLabel} position in millimetres"
        : $"{curve.ValueLabel} in {Speech.Unit(curve.ValueUnit)}";

    private static string Value(double ordinate, CurveRows curve) => Quantity.Typed(ordinate * FieldScale[curve.ValueFamily]);

    // ---------------- the section mode (design §11.4; paired types, Ruling 60) ----------------

    /// <summary>COPY-189 (proposed): the partner line under a section point's identity.</summary>
    public static string PairLine(string other, int index) => $"⇄ Paired with {other} point {index}. Type, kind and x are shared.";

    public const string NoseType = "The nose is always an anchor. It stays at the leading edge with a vertical tangent.";   // COPY-177
    public const string TrailingType = "The trailing-edge point is always an anchor. It moves up and down only.";           // COPY-178
    public const string TrailingClosedType = "The trailing-edge point is always an anchor. It stays on the chord line: the trailing edge is closed.";
    public const string SectionAngles = "Angles are in the section's own chord coordinates.";                                 // COPY-183 (as drawn)
    public const string ThicknessNote = "From the Thickness curve. At each station this shape is scaled to that t/c.";
    public const string EditSection = "Edit section…";                                                                         // COPY-172

    private static SelectionIdentity SectionPointRows(PointRef reference, SectionContext section, List<PropertyGroup> groups)
    {
        var curve = reference.Curve == "upper" ? section.Upper : section.Lower;
        var other = reference.Curve == "upper" ? section.Lower : section.Upper;
        var point = curve.Points.First(item => item.Id == reference.VertexId);
        string surface = SectionPoints.Surface(reference.Curve);
        string otherSide = SectionPoints.Other(reference.Curve);
        bool nose = point.Role == PointRole.Nose;
        bool trailing = point.Role == PointRole.TrailingEnd;
        bool handle = point.Role is PointRole.NoseHandle or PointRole.TrailingHandle or PointRole.AnchorHandle;
        var rows = new List<PropertyRow>();
        var notes = new List<RowMessage>();
        if (nose || trailing)
        {
            string help = nose ? NoseType : point.Freedom == PointFreedom.Fixed ? TrailingClosedType : TrailingType;
            rows.Add(Prose("p:type", "Type", PropertyCopy.AnchorOption) with
            {
                State = RowState.Locked, Description = help, DescriptionAlwaysVisible = true, HelperText = help
            });
        }
        else if (handle)
            rows.Add(Prose("p:type", "Type", "Handle") with { State = RowState.Locked });
        else
        {
            rows.Add(new PropertyRow
            {
                Key = "p:type", Label = "Type · both surfaces", Kind = RowKind.Choice,
                Value = point.Role == PointRole.Anchor ? "anchor" : "control",
                Options = [new RowOption("control", PropertyCopy.ControlOption), new RowOption("anchor", PropertyCopy.AnchorOption)],
                AutomationName = "Type, both surfaces", Target = reference
            });
            if (point.Role == PointRole.Control) notes.Add(new RowMessage(PropertyCopy.ControlDescription, MessageKind.Info));
        }
        bool xFree = point.Freedom is PointFreedom.Free or PointFreedom.SpanOnly;
        bool yFree = point.Freedom is PointFreedom.Free or PointFreedom.ValueOnly;
        rows.Add(SectionValue("p:from", nose ? "x" : "x · both surfaces", point.SpanMeters, xFree, reference, RowAxis.Span,
            "x, both surfaces, in percent of chord"));
        rows.Add(SectionValue("p:aft", "y", point.Ordinate, yFree, reference, RowAxis.Value, "y in percent of chord"));
        groups.Add(new PropertyGroup("pos", "Point", $"{Quantity.Typed(point.SpanMeters * 100)} % c, {Quantity.Typed(point.Ordinate * 100)} % c",
            true, rows, notes));
        if (point.Role == PointRole.Anchor && point.Kind is { } kind)
            groups.Add(SectionTangentGroup(point, curve, reference, kind, section));
        groups.AddRange(SectionGroups(section));
        string title = nose ? "Nose" : $"{surface} surface · point {point.Index + 1} of {curve.Points.Count}";
        var glyph = nose || trailing ? IdentityGlyph.End : point.Role == PointRole.Anchor ? IdentityGlyph.Anchor
            : handle ? IdentityGlyph.Handle : IdentityGlyph.Control;
        string? pair = nose || point.Index >= other.Points.Count ? null : PairLine(otherSide, point.Index + 1);
        return new SelectionIdentity(glyph, title, pair);
    }

    private static PropertyRow SectionValue(string key, string label, double fraction, bool free, PointRef target, RowAxis axis, string name) =>
        free
            ? new PropertyRow
            {
                Key = key, Label = label, Kind = RowKind.Input, Unit = "% c", Family = UnitFamily.Percent,
                Value = Quantity.Typed(fraction * 100), AutomationName = name, Target = target, Axis = axis
            }
            : new PropertyRow
            {
                Key = key, Label = label, Kind = RowKind.Fact, Unit = "% c", Family = UnitFamily.Percent,
                Value = Quantity.Typed(fraction * 100), State = RowState.Locked
            };

    private static PropertyGroup SectionTangentGroup(PointView anchor, CurveView curve, PointRef reference, TangentKind kind, SectionContext section)
    {
        var rows = new List<PropertyRow>
        {
            new()
            {
                Key = "t:kind", Label = "Kind · both surfaces", Kind = RowKind.KindList, Value = kind.ToString(),
                Options = Sections.KindChoices(anchor).Select(choice => new RowOption(choice.Kind.ToString(), KindName(choice.Kind),
                    choice.Kind == kind || choice.Enabled, choice.Reason)).ToArray(),
                AutomationName = "Kind, both surfaces", Target = reference
            }
        };
        string surface = SectionPoints.Surface(reference.Curve);
        foreach (var (handle, toward) in new[] { (anchor.Index - 1, "nose"), (anchor.Index + 1, "tail") })
        {
            if (handle < 0 || handle >= curve.Points.Count) continue;
            var point = curve.Points[handle];
            var target = reference with { VertexId = point.Id };
            var (angle, length) = SectionHandle(point, anchor);
            double chord = section.Facts.StationChordMeters;
            rows.Add(new PropertyRow
            {
                Key = $"h:{toward}-angle", Label = "Angle", Kind = RowKind.Input, Unit = "°", Family = UnitFamily.Angle,
                Value = Quantity.PlacedAngle(angle), AutomationName = $"{surface} handle toward the {toward}, angle in degrees",
                Target = target, Axis = RowAxis.Angle, Subhead = $"{surface} handle toward the {toward}"
            });
            // OQ-4 (Ruling 66): a section handle's length is in mm at the station chord, with % c beside it.
            rows.Add(new PropertyRow
            {
                Key = $"h:{toward}-length", Label = "Length", Kind = RowKind.Input, Unit = "mm", Family = UnitFamily.Length,
                Value = Quantity.Typed(length * chord * 1000), AutomationName = $"{surface} handle toward the {toward}, length in millimetres",
                Description = $"{Quantity.Typed(length * 100)} % c", DescriptionAlwaysVisible = true, MustBePositive = true,
                Target = target, Axis = RowAxis.Length
            });
        }
        return new PropertyGroup("tan", "Tangent", KindName(kind), true, rows, [new RowMessage(SectionAngles, MessageKind.Info)]);
    }

    private static string KindName(TangentKind kind) => kind == TangentKind.Angle ? "Fixed angle" : kind.ToString();

    /// <summary>A section handle's direction from its anchor in the section's own chord coordinates, and its length (chord fractions).</summary>
    public static (double AngleDegrees, double Length) SectionHandle(PointView handle, PointView anchor)
    {
        ArgumentNullException.ThrowIfNull(handle);
        ArgumentNullException.ThrowIfNull(anchor);
        double dx = handle.SpanMeters - anchor.SpanMeters, dy = handle.Ordinate - anchor.Ordinate;
        return (Math.Atan2(dy, dx) * DegreesPerRadian, Math.Sqrt(dx * dx + dy * dy));
    }

    /// <summary>The inverse of <see cref="SectionHandle"/>: where a handle typed by angle and length sits.</summary>
    public static (double X, double Y) SectionHandleAt(PointView anchor, double angleDegrees, double length)
    {
        ArgumentNullException.ThrowIfNull(anchor);
        var (sin, cos) = double.SinCosPi(angleDegrees / 180);
        return (anchor.SpanMeters + length * cos, anchor.Ordinate + length * sin);
    }

    /// <summary>
    /// The Section group (always present in the mode): own t/c and where, t/c at each station that uses the section with
    /// the consequence line, the station t/c intent, LE radius, TE gap and wedge own and at the station, and the counts.
    /// </summary>
    internal static IReadOnlyList<PropertyGroup> SectionGroups(SectionContext section)
    {
        var facts = section.Facts;
        int degree = section.Upper.Knots.Count - section.Upper.Points.Count - 1;
        string source = SourceDisplay(section.Mode.Draft.Bytes, section.Mode.Draft.Profile);
        var rows = new List<PropertyRow>
        {
            Prose("sec:source", "Source", source),
            Prose("sec:own", "Own t/c", $"{Quantity.Typed(facts.OwnThickness * 100)} % at {Quantity.Typed(facts.OwnThicknessX * 100)}") with { Unit = "% c" },
            CamberRow(section.MaxCamber)
        };
        foreach (var (name, station) in section.Stations)
            rows.Add(name == section.Station ? ThicknessField(section) : new PropertyRow
            {
                Key = "sec:tc-" + name, Label = "t/c at " + name, Kind = RowKind.Fact, Unit = "%", Family = UnitFamily.Percent,
                Value = Quantity.PlacedPercent(station.StationThicknessRatio * 100)
            });
        var thickness = rows;
        rows = [];
        rows.Add(new PropertyRow
        {
            Key = "sec:intent", Label = "Station t/c", Kind = RowKind.Choice,
            Value = section.Mode.Draft.Intent == ThicknessIntent.UseSource ? "source" : "channel",
            Options = [new RowOption("channel", "From the Thickness curve"), new RowOption("source", "From this section")],
            AutomationName = "Station t/c"
        });
        rows.Add(Pair("sec:le", "LE radius own", facts.UpperLeRadius * 100, facts.LowerLeRadius * 100, "% c"));
        var first = section.Stations.Count > 0 ? section.Stations[0] : (section.Station, facts);
        bool same = section.Stations.All(item => Math.Abs(item.Facts.StationThicknessRatio - first.Item2.StationThicknessRatio) < 1e-12 &&
                                                Math.Abs(item.Facts.StationChordMeters - first.Item2.StationChordMeters) < 1e-12);
        foreach (var (name, station) in same ? [first] : section.Stations)
            rows.Add(Pair("sec:le-" + name, "LE radius at " + name, station.StationUpperLeRadius * 100, station.StationLowerLeRadius * 100, "% c"));
        string others = string.Join(" and ", section.Stations.Select(item => item.Station).Where(name => name != first.Item1));
        string leNote = same && others.Length > 0 ? $"Upper · lower. {others} is the same (same t/c)." : "Upper · lower.";
        var radius = rows;
        rows = [];
        rows.Add(Pair("sec:te-gap", $"TE gap own · {first.Item1}", facts.TrailingGap * 100, first.Item2.StationTrailingGap * 100, "% c"));
        rows.Add(Pair("sec:te-wedge", $"TE wedge own · {first.Item1}", facts.TrailingWedgeDegrees, first.Item2.StationTrailingWedgeDegrees, "°"));
        rows.Add(Prose("sec:points", "Points", $"{section.Upper.Points.Count} upper · {section.Lower.Points.Count} lower"));
        var activeMatch = section.Matches?.FirstOrDefault(item => item.Assignments.Contains(section.Mode.Draft.Assignment));
        string blendText = activeMatch is null || string.Equals(activeMatch.Kind, "identity", StringComparison.Ordinal)
            ? CfdWorkbench.Analysis.Labels.CompatibleBlendIdenticalValue
            : CfdWorkbench.Analysis.Labels.CompatibleBlendDeviationValue(
                activeMatch.SurfaceDeviationMeters,
                activeMatch.LimitMeters,
                section.BasisStation ?? activeMatch.Profile);
        rows.Add(Prose("sec:blend", "Blend", blendText));
        // The notes sit where the mockup draws them: under the t/c rows and under the LE radius rows (B continuations).
        return
        [
            new PropertyGroup("sec", "Section", $"{section.Mode.Draft.Profile} · {SourceLabel(section.Mode.Draft.Bytes, section.Mode.Draft.Profile)} · degree {degree}", true, thickness,
                [new RowMessage(ThicknessNote, MessageKind.Info)]),
            new PropertyGroup("sec-le", "Section", "", true, radius, [new RowMessage(leNote, MessageKind.Info)], Continues: true),
            new PropertyGroup("sec-te", "Section", "", true, rows, [], Continues: true)
        ];
    }

    // COPY-1992: signed as the probe signs; no sign and no place when it reads 0.00 %; no number when Core refuses the section.
    private static PropertyRow CamberRow((double Value, double X)? camber) => (camber is not var (value, x)
        ? Prose("sec:camber", "Max camber", "Unavailable") with { State = RowState.Unavailable, Unit = "" }
        : Quantity.Typed(value * 100) == "0.00" ? Prose("sec:camber", "Max camber", "0.00 %") with { Unit = "" }   // empty, not null: the row keeps its unit column
        : Prose("sec:camber", "Max camber", $"{Quantity.Typed(value * 100)} % at {Quantity.Typed(x * 100)}") with { Unit = "% c" }) with
    {
        Description = "Measured on the curve this app holds, halfway between the surfaces. An imported section is a fit, so the place can differ from its nominal value."
    };

    // The edited station's t/c is the one editable value of the group (m12c §11.4.1): a target, in % of its chord or in mm.
    private static PropertyRow ThicknessField(SectionContext section)
    {
        bool millimetres = section.ThicknessInMillimetres;
        var (ratio, chord) = (section.Facts.StationThicknessRatio, section.Facts.StationChordMeters);
        return new PropertyRow
        {
            Key = SectionThickness.RowKey, Label = SectionThickness.Label(section.Station), Kind = RowKind.Input,
            Unit = millimetres ? "mm" : "% c", Family = millimetres ? UnitFamily.Length : UnitFamily.Percent,
            Value = SectionThickness.Shown(ratio, chord, millimetres), ThicknessChoice = (millimetres, section.ThicknessAllStations, section.Station),
            Description = SectionThickness.Fact(ratio, chord, millimetres, section.ThicknessAllStations, section.Station), DescriptionAlwaysVisible = true,
            Message = section.Mode.LastReport?.StationThickness is { Stations: 1 } change ? new RowMessage(SectionThickness.BetweenStations(change), MessageKind.Info) : null,
            HelperText = SectionThickness.Help(section.Station), AutomationName = SectionThickness.Label(section.Station)
        };
    }

    /// <summary>The recorded source's name for an already-parsed provenance, by the one Core lookup.</summary>
    public static string SourceName(Provenance provenance) => provenance.SourceName(CatalogOrEmpty);

    /// <summary>The recorded source's name for a profile in these bytes, by the one Core lookup.</summary>
    public static string SourceName(byte[] foil, string profile) =>
        SourceName(Provenance.Parse(FoilSource.Parse(foil).Profile(profile)?.Provenance));

    private static IReadOnlyList<CatalogEntry> CatalogOrEmpty()
    {
        try { return Catalog.Load(); }
        catch (ContractError) { return []; }
    }

    /// <summary>The Browser-row and group-title source part: the name, "Modified from" the name, or "Source not recorded".</summary>
    public static string SourceLabel(byte[] foil, string profile)
    {
        var provenance = Provenance.Parse(FoilSource.Parse(foil).Profile(profile)?.Provenance);
        return provenance.SourceLabel(SourceName(provenance));
    }

    public static string SourceDisplay(byte[] foil, string profile)
    {
        var provenance = Provenance.Parse(FoilSource.Parse(foil).Profile(profile)?.Provenance);
        string display = provenance.ChipText(SourceName(provenance));
        return provenance.Rights == RightsClass.NotRecorded ? display : display + " (" + provenance.Rights.ToString().ToUpperInvariant() + ")";
    }

    private static PropertyRow Pair(string key, string label, double first, double second, string unit) => new()
    {
        Key = key, Label = label, Kind = RowKind.Fact, Unit = unit,
        Value = $"{Quantity.Typed(first)} · {Quantity.Typed(second)}"
    };


    private static SelectionIdentity SectionOnly(SectionContext section, List<PropertyGroup> groups)
    {
        groups.AddRange(SectionGroups(section));
        return new SelectionIdentity(IdentityGlyph.Station, $"{section.Station} section", "Select a point to change it.");
    }

    // ---------------- Analysis (A3a §18.5 rows 18-27): the projection's rows, verbatim ----------------

    private static readonly string[] AnalysisFoilGroups = ["Wing result", "Conditions", "Labels", "Section (2D)"];

    /// <summary>
    /// The Properties pane in Analysis. A station shows the strip of the wing run under <see cref="CfdWorkbench.Analysis.Labels.StripHeader"/>
    /// (<c>StripAt</c>) and its Section (2D) group; anything else shows the wing result, conditions, labels and Section (2D). Every
    /// value and note is the projection's <c>ResultRow</c> text, never reworded; the CAD rows are read-only here (Wing locked).
    /// </summary>
    private static PropertiesModel AnalysisModel(Selection selection, AuthoredProjection projection, WingEstimates? estimates,
        CfdWorkbench.Analysis.AnalysisViewModel view, PropertiesContext context, List<PropertyGroup> groups)
    {
        SelectionIdentity identity;
        var shown = new List<PropertyGroup>();
        if (view.ErrorCard is { } error)
            shown.Add(new PropertyGroup("ana-error", "Analysis failed", "", false, [], [new RowMessage(error, MessageKind.Warning)]));
        if (view.State == CfdWorkbench.Analysis.RunState.Running)
            shown.Add(new PropertyGroup("ana-skeleton", "Evaluating", "", false,
                [.. new[] { "CL", "CDi (Trefftz)", "Envelope" }.Select(label =>
                    new PropertyRow { Key = "a:skeleton:" + label, Label = label, Kind = RowKind.Fact, Value = "…", Dimensionless = true })], []));
        if (selection is Selection.Station station && station.Index >= 0 && station.Index < projection.Assignments.Count)
        {
            identity = StationRows(station, projection, context.Plan, context.Frame, context.StationSource, groups);
            // Analysis never edits the revision (§4): the Station group's "Edit section…" link is not offered here.
            groups[0] = groups[0] with { Rows = [.. groups[0].Rows.Where(row => row.Kind != RowKind.Action)] };
            var strip = CfdWorkbench.Analysis.AnalysisProjection.StripAt(view, station.Eta);
            shown.Add(AnalysisGroup("ana-strip", strip.Title, strip.Rows));
            if (view.Groups.FirstOrDefault(group => group.Title == "Section (2D)") is { } section)
                shown.Add(AnalysisGroup("ana-section", section.Title, section.Rows));
        }
        else
        {
            string name = projection.Name ?? "Unnamed";
            identity = new SelectionIdentity(IdentityGlyph.Foil, name, selection is Selection.Points ? "Foil" : "Foil · nothing selected");
            foreach (string title in AnalysisFoilGroups)
                if (view.Groups.FirstOrDefault(group => group.Title == title) is { } group)
                    shown.Add(AnalysisGroup("ana-" + title.ToLowerInvariant().Replace(" ", "-"), group.Title, group.Rows,
                        title == "Conditions" ? context.ConditionsSummary ?? "" : ""));
        }
        // The Tier row is the mockup's chip above the groups: its value moves out of the Wing result group, text unchanged.
        string? tier = null;
        for (int index = 0; index < shown.Count; index++)
        {
            var tierRow = shown[index].Rows.FirstOrDefault(row => row.Label == "Tier");
            if (tierRow is null) continue;
            tier = tierRow.Value;
            shown[index] = shown[index] with { Rows = [.. shown[index].Rows.Where(row => row != tierRow)] };
        }
        groups.AddRange(shown);
        var (wing, availability) = Wing(projection, estimates, ShellMode.Analysis, context);
        return new PropertiesModel(identity, groups, wing, view.Banner is { } banner ? new RowMessage(banner, MessageKind.Info) : null,
            AvailabilityStatus: availability, TierChip: tier);
    }

    private static PropertyGroup AnalysisGroup(string id, string title, IReadOnlyList<CfdWorkbench.Analysis.ResultRow> rows, string summary = "") =>
        new(id, title, summary, true, [.. rows.Select(row => AnalysisRow(title, row))], []);

    /// <summary>One <c>ResultRow</c> as a Fact row: its note is the always-visible help line; text values are wide, numbers carry their unit.</summary>
    private static PropertyRow AnalysisRow(string group, CfdWorkbench.Analysis.ResultRow row)
    {
        bool number = row.Value.Length > 0 && (char.IsAsciiDigit(row.Value[0]) || row.Value[0] == '-' && row.Value.Length > 1 && char.IsAsciiDigit(row.Value[1]));
        return new PropertyRow
        {
            Key = "a:" + group + ":" + row.Label, Label = row.Label, Kind = RowKind.Fact, Value = row.Value,
            Unit = row.Unit, Dimensionless = number && row.Unit is null,
            Description = row.Note, DescriptionAlwaysVisible = row.Note is not null
        };
    }

    // ---------------- the Wing (always last; never collapsible) ----------------

    private static (PropertyGroup Group, string? Status) Wing(AuthoredProjection projection, WingEstimates? estimates, ShellMode mode,
        PropertiesContext context)
    {
        double spanMeters = estimates?.SpanMeters ?? (projection.HalfSpanMeters ?? 0) * 2;
        var rows = new List<PropertyRow>();
        var notes = new List<RowMessage>();
        if (mode is ShellMode.SectionEditor or ShellMode.Analysis)
        {
            foreach (var (key, label, meters) in new[] { ("w:span", "Span", spanMeters),
                         ("w:root", "Root chord", estimates?.RootChordMeters ?? double.NaN),
                         ("w:tip", "Tip chord", estimates?.TipChordMeters ?? double.NaN) })
                rows.Add(Length(key, label, meters, locked: true) with { HelperText = PropertyCopy.SetInWorkspace });
            notes.Add(new RowMessage(PropertyCopy.SetInWorkspace, MessageKind.Reason));
        }
        else
        {
            rows.Add(SpanField(spanMeters));
            // Ruling 96: while a limit holds the drag, the held row says so in the strip's words (COPY-F beside the tip value).
            var rootRow = LengthInput("w:root", "Root chord", estimates?.RootChordMeters ?? double.NaN, "Root chord in millimetres", null, nudge: false) with { MustBePositive = true };
            if (context.Limit is { Kind: GestureLimitKind.RootMaximum } rootLimit)
                rootRow = rootRow with { Description = TipChord.HoldText(rootLimit), DescriptionAlwaysVisible = true };
            rows.Add(rootRow);
            // COPY-108: a closing tip is a statement, not a dimension to type.
            // Ruling 280: Tip chord is the flat tip edge; under Round tip the rule sets it, so it is not typed (RTIP2-COPY-06).
            var tipRow = context.Plan is { RoundTip: true }
                ? Length("w:tip", "Tip chord", estimates?.TipChordMeters ?? double.NaN, locked: true) with { Description = TipCopy.SetByRoundTip, DescriptionAlwaysVisible = true }
                : estimates is not null && estimates.TipChordMeters <= 1e-9
                ? Prose("w:tip", "Tip chord", PropertyCopy.TipCloses) with { State = RowState.Locked }
                : LengthInput("w:tip", "Tip chord", estimates?.TipChordMeters ?? double.NaN, "Tip chord in millimetres", null, nudge: false) with { MustBePositive = true };
            if (context.Limit is { Kind: GestureLimitKind.TipMinimum or GestureLimitKind.TipAlreadyUnder } tipLimit && tipRow.Kind == RowKind.Input)
                tipRow = tipRow with
                {
                    Description = tipLimit.Kind == GestureLimitKind.TipMinimum ? PropertyCopy.AtMinimum(estimates?.TipChordMeters ?? tipLimit.LimitMeters) : TipChord.AlreadyUnderText,
                    DescriptionAlwaysVisible = true
                };
            rows.Add(tipRow);
        }

        // Per-quantity availability (§10.1): one non-finite estimate never blanks its neighbours (BLANK-ESTIMATE).
        bool noArea = estimates is null || !double.IsFinite(estimates.AreaSquareMeters) || estimates.AreaSquareMeters <= 0;
        double Pick(Func<WingEstimates, double> value) => noArea ? double.NaN : value(estimates!);
        PropertyRow Row(string key, string label, Func<WingEstimates, double> value, Func<double, string> format, string unit)
        {
            double picked = Pick(value);
            return Estimate(key, label, format(picked), unit, double.IsFinite(picked));
        }
        var estimateRows = new[]
        {
            Row("e:mean", "Mean chord", e => e.MeanChordMeters, Quantity.DerivedLength, "mm"),
            Row("e:mac", "MAC", e => e.MacMeters, Quantity.DerivedLength, "mm"),
            Row("e:maxtc", "Max t/c", e => e.MaxThicknessRatio, Quantity.MaxThickness, "%"),
            Row("e:ar", "AR", e => e.AspectRatio, Quantity.AspectRatio, "b²/S") with { Dimensionless = true },
            Row("e:area", "Area", e => e.AreaSquareMeters, Quantity.AreaSquareCentimetres, "cm²")
        };
        rows.AddRange(estimateRows);
        var unavailable = estimateRows.Where(row => row.State == RowState.Unavailable).ToArray();
        bool allUnavailable = unavailable.Length == estimateRows.Length;
        string? status = null;
        if (allUnavailable)
        {
            string reason = estimates is null ? "the estimates could not be computed for this shape" : "the leading and trailing edges cross";
            notes.Add(new RowMessage(PropertyCopy.Unavailable(reason), MessageKind.Warning));
            status = PropertyCopy.UnavailableStatus("Estimates", reason);
        }
        else if (unavailable.Length > 0)
        {
            string what = Join(unavailable.Select(row => row.Label));
            notes.Add(new RowMessage(PropertyCopy.Unavailable(
                $"{what} did not converge for this shape; the other estimates are current"), MessageKind.Warning));
            status = PropertyCopy.UnavailableStatus(what, "did not converge for this shape");
        }
        GroupChip? chip = context.Preview ? GroupChip.Preview
            : context.Checking ? GroupChip.Checking
            : allUnavailable ? GroupChip.Unavailable
            : null;
        return (new PropertyGroup("wing", "Wing", "", false, rows, notes, chip), status);
    }

    // ---------------- row builders ----------------

    /// <summary>The Wing's Span field (b, the only quantity labelled "Span", MC-6).</summary>
    public static PropertyRow SpanField(double spanMeters) =>
        LengthInput("w:span", "Span", spanMeters, "Span in millimetres", null, nudge: false) with { MustBePositive = true };

    private static PropertyRow TypeRow(PointView point, CurveRows curve) => new()
    {
        Key = "p:type",
        Label = "Type",
        Kind = RowKind.Choice,
        Value = point.Role == PointRole.Anchor ? "anchor" : "control",
        Options = [new RowOption("control", PropertyCopy.ControlOption), new RowOption("anchor", PropertyCopy.AnchorOption)],
        Description = point.Role == PointRole.Anchor ? PropertyCopy.AnchorDescription
            : PropertyCopy.ControlDescription + PropertyCopy.AddsHandles.Replace("the rail", "the " + curve.Noun, StringComparison.Ordinal),
        AutomationName = "Type",
        Target = new PointRef(point.Curve, point.Id)
    };

    private static PropertyRow KindRow(PointView anchor, TangentKind kind, string name, bool readOnly) => new()
    {
        Key = "t:kind",
        Label = "Tangent kind",
        Kind = readOnly ? RowKind.Fact : RowKind.KindList,
        Value = kind.ToString(),
        Options = [new RowOption(nameof(TangentKind.Smooth), "Smooth"), new RowOption(nameof(TangentKind.Symmetric), "Symmetric"),
            new RowOption(nameof(TangentKind.Corner), "Corner")],
        Description = PropertyCopy.KindDescription(kind),
        AutomationName = name,
        State = readOnly ? RowState.Locked : RowState.Normal,
        Target = new PointRef(anchor.Curve, anchor.Id)
    };

    /// <summary>A fact that is words, not a quantity (Name, Type, Section, "Tip closes …").</summary>
    private static PropertyRow Prose(string key, string label, string value) => new()
    {
        Key = key, Label = label, Kind = RowKind.Fact, Value = value
    };

    /// <summary>A dimensionless quantity (η, a count, a degree).</summary>
    private static PropertyRow Count(string key, string label, string value) => new()
    {
        Key = key, Label = label, Kind = RowKind.Fact, Value = value, Dimensionless = true
    };

    private static PropertyRow Length(string key, string label, double meters, bool locked = false) => new()
    {
        Key = key, Label = label, Kind = RowKind.Fact, Unit = "mm", Family = UnitFamily.Length,
        Value = double.IsFinite(meters) ? Quantity.TypedLength(meters) : "Unavailable",
        State = !double.IsFinite(meters) ? RowState.Unavailable : locked ? RowState.Locked : RowState.Normal
    };

    private static PropertyRow AngleFact(string key, string label, double degrees) => new()
    {
        Key = key, Label = label, Kind = RowKind.Fact, Unit = "°", Family = UnitFamily.Angle, Value = Quantity.PlacedAngle(degrees)
    };

    private static PropertyRow Mixed(string key, string label, string unit, UnitFamily family) => new()
    {
        Key = key, Label = label, Kind = RowKind.Fact, Unit = unit, Family = family, Value = "Mixed", State = RowState.Mixed
    };

    /// <summary>A curve's value (Aft, Height, Twist, t/c) as a typed field in the curve's display unit (§3.6).</summary>
    private static PropertyRow ValueInput(string key, string label, double ordinate, CurveRows curve, string name, PointRef target) => new()
    {
        Key = key, Label = label, Kind = RowKind.Input, Unit = curve.ValueUnit, Family = curve.ValueFamily,
        Value = double.IsFinite(ordinate) ? Value(ordinate, curve) : "", AutomationName = name, Nudge = true, Target = target,
        Axis = RowAxis.Value
    };

    private static PropertyRow ValueFact(string key, string label, double ordinate, CurveRows curve, bool locked) => new()
    {
        Key = key, Label = label, Kind = RowKind.Fact, Unit = curve.ValueUnit, Family = curve.ValueFamily,
        Value = double.IsFinite(ordinate) ? Value(ordinate, curve) : "Unavailable",
        State = !double.IsFinite(ordinate) ? RowState.Unavailable : locked ? RowState.Locked : RowState.Normal
    };

    /// <summary>A handle's From root: a field when its freedom allows span motion, else a locked fact.</summary>
    private static PropertyRow SpanRow(string key, string label, PointView point, bool readOnly, string name) =>
        !readOnly && point.Freedom is PointFreedom.Free or PointFreedom.SpanOnly
            ? LengthInput(key, label, point.SpanMeters, name, new PointRef(point.Curve, point.Id), nudge: true) with { Axis = RowAxis.Span }
            : Length(key, label, point.SpanMeters, locked: true);

    /// <summary>A handle's value: a field when its freedom allows value motion, else a locked fact.</summary>
    private static PropertyRow ValueRow(string key, string label, PointView point, CurveRows curve, bool readOnly, string name) =>
        !readOnly && point.Freedom is PointFreedom.Free or PointFreedom.ValueOnly
            ? ValueInput(key, label, point.Ordinate, curve, name, new PointRef(point.Curve, point.Id))
            : ValueFact(key, label, point.Ordinate, curve, locked: true);

    private static PropertyRow HandleLength(string key, string label, double meters, string name, PointRef target) =>
        LengthInput(key, label, meters, name, target, nudge: true) with { MustBePositive = true, Axis = RowAxis.Length };

    private static PropertyRow Estimate(string key, string label, string value, string unit, bool available) => new()
    {
        Key = key, Label = label, Kind = RowKind.Estimate, Unit = unit,
        Value = available ? value : "Unavailable",
        State = available ? RowState.Normal : RowState.Unavailable
    };

    private static PropertyRow LengthInput(string key, string label, double meters, string name, PointRef? target, bool nudge) => new()
    {
        Key = key, Label = label, Kind = RowKind.Input, Unit = "mm", Family = UnitFamily.Length,
        Value = double.IsFinite(meters) ? Quantity.TypedLength(meters) : "",
        AutomationName = name, Nudge = nudge, Target = target
    };

    private static PropertyRow AngleInput(string key, string label, double degrees, string name, PointRef target) => new()
    {
        Key = key, Label = label, Kind = RowKind.Input, Unit = "°", Family = UnitFamily.Angle,
        Value = Quantity.PlacedAngle(degrees), AutomationName = name, Nudge = true, AngleBounded = true, Target = target,
        Axis = RowAxis.Angle
    };

    /// <summary>Locked and mixed facts carry their group's reason note as help text (§10.5).</summary>
    private static List<PropertyRow> Lock(List<PropertyRow> rows, List<RowMessage> notes)
    {
        string? reason = notes.FirstOrDefault(note => note.Kind == MessageKind.Reason)?.Text;
        return reason is null ? rows
            : rows.Select(row => row.State is RowState.Locked or RowState.Mixed && row.HelperText is null
                ? row with { HelperText = reason } : row).ToList();
    }

    private static string Join(IEnumerable<string> items)
    {
        var list = items.ToList();
        return list.Count <= 1 ? string.Concat(list) : string.Join(", ", list.Take(list.Count - 1)) + " and " + list[^1];
    }
}
