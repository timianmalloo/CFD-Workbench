namespace CfdWorkbench.Core;

/// <summary>
/// One radius-handle gesture on a tip corner (docs/specs/rounded-wing-tips.md B1, plan view). The source is parsed once at
/// the press; each frame then asks <see cref="RadiusAt"/> for the radius whose blend ends where the pointer is on the tip line,
/// and <see cref="View"/> for the plan to draw at that radius. Nothing is stored or committed here: the release commits
/// through <see cref="AuthoringSession.SetTipCornerRadius"/>, so a cancelled drag leaves no trace.
/// </summary>
public sealed class TipCornerDrag
{
    private readonly SourceParse parsed;
    private readonly Definition definition;

    private TipCornerDrag(SourceParse parsed, Definition definition, string rail, double? maxRadiusMeters)
    {
        this.parsed = parsed;
        this.definition = definition;
        Rail = rail;
        StartRadiusMeters = definition.Corners.For(rail);
        MaxRadiusMeters = maxRadiusMeters ?? TipCornerMath.MaxRadiusMeters(definition, rail);
        MinimumFlatMeters = TipChord.MinimumMeters(TipCornerMath.RootChordMeters(definition));
        CornerOrdinateMeters = definition.Curves[rail].Points[^1][1];
        FlatBindsAtMax = FlatTipEdgeMeters(MaxRadiusMeters + 1e-5) < MinimumFlatMeters;
    }

    /// <summary><c>leading</c> or <c>trailing</c>.</summary>
    public string Rail { get; }
    /// <summary>The stored radius when the drag began (0 = sharp).</summary>
    public double StartRadiusMeters { get; }
    /// <summary>The largest radius that fits beside the other corner as stored, truncated to 0.01 mm.</summary>
    public double MaxRadiusMeters { get; }
    /// <summary>The minimum flat tip edge (the minimum tip chord).</summary>
    public double MinimumFlatMeters { get; }
    /// <summary>x of the corner point on the tip line.</summary>
    public double CornerOrdinateMeters { get; }
    /// <summary>True when the flat minimum, not the edge's last control point, sets <see cref="MaxRadiusMeters"/> (RTIP2-COPY-11).</summary>
    public bool FlatBindsAtMax { get; }

    /// <summary>
    /// Begins a drag on <paramref name="rail"/> of <paramref name="source"/>. Throws <c>DSL-TARGET</c> for a non-foil or another
    /// channel, and <c>DSL-LOCK</c> under Round tip or on an edge with a legacy vertical tip tangent (the radius is not editable there).
    /// <paramref name="maxRadiusMeters"/> is this revision's <see cref="TipCornerState"/> max when the caller holds it (the search costs 35-70 ms).
    /// </summary>
    public static TipCornerDrag Begin(byte[] source, string rail, double? maxRadiusMeters = null)
    {
        ArgumentNullException.ThrowIfNull(source);
        Guard.Require(rail is "leading" or "trailing", "DSL-TARGET");
        var parsed = FoilSource.Parse(source);
        Guard.Require(parsed.IsParsed && parsed.Definition is { Kind: "foil" }, "DSL-TARGET");
        var definition = parsed.Definition!;
        Guard.Require(!definition.Corners.Round && !TipCapMath.IsVerticalTip(definition.Curves[rail]), "DSL-LOCK");
        return new(parsed, definition, rail, maxRadiusMeters);
    }

    /// <summary>The radius whose blend ends at <paramref name="handleOrdinateMeters"/> on the tip line; 0 at or outside the corner. Not clamped to the max.</summary>
    public double RadiusAt(double handleOrdinateMeters) => TipCornerMath.RadiusEndingAt(definition, Rail, handleOrdinateMeters);

    /// <summary>The flat tip edge with this corner at <paramref name="radiusMeters"/> and the other as stored; NaN when the blend does not fit the edge.</summary>
    public double FlatTipEdgeMeters(double radiusMeters)
    {
        string other = Rail == "leading" ? "trailing" : "leading";
        double le = Rail == "leading" ? radiusMeters : definition.Corners.For(other);
        double te = Rail == "trailing" ? radiusMeters : definition.Corners.For(other);
        return TipCornerMath.FlatFor(definition, le, te) ?? double.NaN;
    }

    /// <summary>The plan with this corner at <paramref name="radiusMeters"/> (Rounded corners), basis <c>preview</c>; corners that do not fit draw the authored outline.</summary>
    public PlanformView View(double radiusMeters, long generation)
    {
        var corners = Rail == "leading" ? definition.Corners with { Leading = radiusMeters } : definition.Corners with { Trailing = radiusMeters };
        var preview = definition with { Corners = corners };
        return new("", "preview", generation, "4.3", definition.HalfSpan, Planform.Project(preview, "leading", 16),
            Planform.Project(preview, "trailing", 16), parsed.Authored().Assignments);
    }
}
