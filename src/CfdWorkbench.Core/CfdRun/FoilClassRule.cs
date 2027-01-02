namespace CfdWorkbench.Core.CfdRun;

/// <summary>
/// What a foil is classified by (docs/design/foil-classes.md, section 1), from its definition alone. Lengths in metres, angles in degrees.
/// <paramref name="TightestTurnMeters"/>: null where the outline near the tip never turns by 45 degrees.
/// </summary>
public sealed record FoilMeasures(
    double OutlineSlope,
    double TipFaceShare,
    double? TightestTurnMeters,
    bool RoundedCap,
    double FrontAngleDeg,
    double FrontCornerDeg,
    double LeastThickness,
    double GreatestThickness,
    double TipChordMeters,
    double TipThicknessMeters);

/// <summary>One measure as it was judged: the value, and the limit then in force where one applied. A value of null was looked for and is not there.</summary>
public sealed record CfdFoilMeasure(string Name, double? Value, string Unit, double? Limit);

/// <summary>
/// The class of a foil as a fact of one run (FR-374): by which rules this foil was judged, then. It is never worked out again for an old row.
/// <paramref name="Also"/> holds the other rules that held. <paramref name="ShownWing"/> is the wing that the closing-tip mesher was shown on and
/// that is at least as hard as this foil in every measure; null where there is none, or the class does not ask. <paramref name="Edit"/> is the one
/// change (<see cref="FoilEdit"/>) that was made on this foil's own drawing and gave it a class with a mesher of the product; null where none did.
/// </summary>
public sealed record CfdFoilClass(
    string Class,
    int RuleVersion,
    IReadOnlyList<string> Also,
    IReadOnlyList<CfdFoilMeasure> Measures,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] string? ShownWing = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] string? Edit = null);

/// <summary>
/// The class of a foil before anything is meshed, and the mesher that was shown on it (docs/design/foil-classes.md; Ruling 457). Each limit is the
/// last wing that was meshed as drawn (docs/proof/foil-classes), or the mesher's own constant; a new limit, order or cover is a new
/// <see cref="RuleVersion"/>.
/// </summary>
public static class FoilClassRule
{
    public const int RuleVersion = 1;

    /// <summary>The code of a wing that gave no class: its run is refused, since nothing is known of what its mesh may be solved as.</summary>
    public const string RefusalCode = "CFD-CLASS-MEASURE";

    public const string NotALoft = "not-a-loft", FrontCorner = "front-corner", ClosingTip = "closing-tip", CorneredTip = "cornered-tip", RoundedCap = "rounded-cap",
        SteepWinglet = "steep-winglet", ThinSection = "thin-section", ThickSection = "thick-section", Winglet = "winglet", PlainTip = "plain-tip";

    /// <summary>In the order in which they are asked. The first rule that holds is the class; the last always holds.</summary>
    public static readonly IReadOnlyList<string> Classes =
        [NotALoft, FrontCorner, ClosingTip, CorneredTip, RoundedCap, SteepWinglet, ThinSection, ThickSection, Winglet, PlainTip];

    /// <summary>The id of the closing-tip mesher. Nobody may choose it yet (<see cref="ClosingTipMesh.Offered"/>).</summary>
    public const string ClosingTipMesher = WingShapeDeviation.ClosingTipMesher;

    public const string Slope = "outline-slope", TipFace = "tip-face-share", Turn = "tightest-turn", Angle = "front-angle", Corner = "front-corner",
        Least = "least-thickness", Greatest = "greatest-thickness", TipChord = "tip-chord", TipThickness = "tip-thickness";

    public const double MaxFrontCornerDeg = 0.0261, MaxPlainFrontAngleDeg = 19.2438, MaxWingletAngleDeg = 45, MinThickness = 0.09, MaxThickness = 0.15, MinNarrowTipThicknessMm = 5.28;

    /// <summary>A wing that the closing-tip mesher has meshed as drawn. A foil is held against one of them at a time, so no mixture of two is ever called shown.</summary>
    internal sealed record Shown(string Wing, double TipFaceShare, double TurnMm, double Slope, double LeastThickness, double GreatestThickness, double TipThicknessMm, double FrontAngleDeg)
    {
        /// <summary>No harder in the two measures that make a tip a closing one.</summary>
        internal bool HasOutline(FoilMeasures m) => m.TipFaceShare <= TipFaceShare && !(m.TightestTurnMeters is { } turn && Round(turn * 1000, 4) < TurnMm);

        /// <summary>No harder in any measure.</summary>
        internal bool Covers(FoilMeasures m) => HasOutline(m) && !m.RoundedCap && Round(m.OutlineSlope, 4) <= Slope && m.LeastThickness >= LeastThickness
            && m.GreatestThickness <= GreatestThickness && Round(m.TipThicknessMeters * 1000, 4) >= TipThicknessMm && m.FrontAngleDeg <= FrontAngleDeg;
    }

    internal static readonly IReadOnlyList<Shown> ShownWings =
    [
        new("closing-sheared-ellipse", 0.043731, 3.2014, 5.5461, 0.084, 0.118, 0.4244, 12.9246),
        new("closing-sheared-ellipse-gull5", 0.043731, 3.2014, 5.5461, 0.084, 0.118, 0.4244, 14.8922),
        new("recipe-SweptInflectedSurf tip chord 10 and round tip", 0.053991, 5.2661, 5.6948, 0.084, 0.118, 0.5357, 12.9246)
    ];

    /// <summary>The class of a drawn foil, with the one change that was tried on it and gave it a mesher.</summary>
    public static CfdFoilClass Of(byte[] source, CancellationToken cancellation = default)
    {
        var foil = Of(Measure(source, cancellation));
        return foil with { Edit = FoilEdit.Proven(source, foil, cancellation) };
    }

    /// <summary>
    /// The class of these measures. <paramref name="fit"/>: how far the loft fitted to an imported shape is from it, null for a foil drawn here.
    /// A measure that is no number gives no class but a refusal (FR-355).
    /// </summary>
    public static CfdFoilClass Of(FoilMeasures m, CfdShapeDeviation? fit = null)
    {
        ArgumentNullException.ThrowIfNull(m);
        double[] all = [m.OutlineSlope, m.TipFaceShare, m.TightestTurnMeters ?? 0, m.FrontAngleDeg, m.FrontCornerDeg, m.LeastThickness, m.GreatestThickness, m.TipChordMeters, m.TipThicknessMeters];
        if (!all.All(double.IsFinite)) throw new ContractError(RefusalCode, "The foil was not classified: one of its measures is not a number.");
        bool steep = m.OutlineSlope > StructuredWingMesh.Options.SteepTipSlopeThreshold, closes = ShownWings.Any(w => w.HasOutline(m));
        bool narrow = m.TipChordMeters < StructuredWingMesh.Options.NarrowTipChordMeters;
        bool Holds(string rule) => rule switch
        {
            NotALoft => WingShapeRule.Flagged(fit),
            FrontCorner => m.FrontCornerDeg > MaxFrontCornerDeg,
            ClosingTip => steep && closes,
            CorneredTip => steep && !closes,
            RoundedCap => m.RoundedCap,
            SteepWinglet => m.FrontAngleDeg > MaxWingletAngleDeg,
            ThinSection => m.LeastThickness < MinThickness || narrow && Round(m.TipThicknessMeters * 1000, 4) < MinNarrowTipThicknessMm,
            ThickSection => m.GreatestThickness > MaxThickness,
            Winglet => m.FrontAngleDeg > MaxPlainFrontAngleDeg && m.FrontAngleDeg <= MaxWingletAngleDeg,
            _ => true
        };
        string[] held = [.. Classes.Where(Holds)];
        // The limits of a tip that is no closing one are the shown wing with the largest tip face: the nearest that there is.
        var shown = ShownWings.FirstOrDefault(w => w.Covers(m)) ?? ShownWings.FirstOrDefault(w => w.HasOutline(m)) ?? ShownWings.MaxBy(w => w.TipFaceShare)!;
        return new CfdFoilClass(held[0], RuleVersion, [.. held.Skip(1).Where(r => r != PlainTip)],
        [
            new(Slope, m.OutlineSlope, "1", StructuredWingMesh.Options.SteepTipSlopeThreshold),
            new(TipFace, m.TipFaceShare, "1", steep ? shown.TipFaceShare : null),
            new(Turn, m.TightestTurnMeters, "m", steep ? shown.TurnMm / 1000 : null),
            new(Angle, m.FrontAngleDeg, "deg", m.FrontAngleDeg > MaxPlainFrontAngleDeg ? MaxWingletAngleDeg : MaxPlainFrontAngleDeg),
            new(Corner, m.FrontCornerDeg, "deg", MaxFrontCornerDeg),
            new(Least, m.LeastThickness, "1", MinThickness),
            new(Greatest, m.GreatestThickness, "1", MaxThickness),
            new(TipChord, m.TipChordMeters, "m", StructuredWingMesh.Options.NarrowTipChordMeters),
            new(TipThickness, m.TipThicknessMeters, "m", narrow ? MinNarrowTipThicknessMm / 1000 : null)
        ], held[0] == ClosingTip && shown.Covers(m) ? shown.Wing : null);
    }

    /// <summary>
    /// The mesher that was shown on foils like this one, null where none was. Today's has the last two classes, so no other rule holds there; the
    /// closing-tip mesher needs a shown wing that covers every measure, and with it every other rule.
    /// </summary>
    public static string? ProvenMesher(CfdFoilClass foil)
    {
        ArgumentNullException.ThrowIfNull(foil);
        return foil.Class switch
        {
            Winglet or PlainTip => WingShapeDeviation.StructuredMesher,
            ClosingTip when foil.ShownWing is not null => ClosingTipMesher,
            _ => null
        };
    }

    /// <summary>Whether a winglet's cells are to be read before its solve: it may also be one beside a class of another name.</summary>
    public static bool IsWinglet(CfdFoilClass foil)
    {
        ArgumentNullException.ThrowIfNull(foil);
        return new[] { foil.Class }.Concat(foil.Also).Any(r => r is Winglet or SteepWinglet);
    }

    /// <summary>
    /// The measures from the product's own placement. Slope and tip chord are kept unrounded, as the mesher compares them; every other measure is
    /// rounded before it is compared, so that the wing that sets a limit is inside it on both processors.
    /// </summary>
    public static FoilMeasures Measure(byte[] source, CancellationToken cancellation = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        var drawn = FoilSource.Parse(source).Definition ?? throw new ContractError(RefusalCode, "The foil was not classified: its definition cannot be read.");
        double half = Placement.TipOf(source).HalfSpanMeters;

        // The outline of the last 60 mm, or of the whole half span where that is shorter: out along the leading edge, across the tip, back along the trailing edge.
        const double Outer = 0.06;
        double[] inboard = [.. Enumerable.Range(0, 1501).Select(i => Math.Min(Outer, half) * Math.Pow(i / 1500.0, 2))];
        var near = Placement.PlacedSections(source, [.. inboard.Select(d => Math.Max(0, 1 - d / half))], [0.0, 1.0], cancellation);
        double tipChord = near[0].Upper[^1].X - near[0].Upper[0].X;
        (double X, double Y)[] outline = [.. inboard.Select((d, i) => (near[i].Upper[0].X, half - d)).Reverse(), .. inboard.Select((d, i) => (near[i].Upper[^1].X, half - d))];

        double[] span = [.. Enumerable.Range(0, 2001).Select(i => i / 2000.0)];
        double[] thickness = [.. span.Select(e => ChannelEvaluator.At(drawn.Curves["thickness"], e))];
        var height = drawn.Curves["dihedral"];
        double Angle(double from, double to) => Math.Atan((ChannelEvaluator.At(height, to) - ChannelEvaluator.At(height, from)) / ((to - from) * half)) / PlacementRule.RadiansPerDegree;
        double steepest = span.Skip(1).Select((e, i) => Math.Abs(Angle(span[i], e))).Aggregate(0.0, Math.Max);
        // A corner needs a knot of the height curve, so the direction is compared on both sides of each one.
        const double Step = 1e-5;
        double corner = height.Knots.Distinct().Where(k => k > 0 && k < 1).Select(k => SplineBasis.Combine(height.Knots, height.Degree, height.Points, k, 0))
            .Select(e => Math.Abs(Angle(e, e + Step) - Angle(e - Step, e))).Aggregate(0.0, Math.Max);
        double? turn = TightestTurn(outline, 45);
        double tipThickness = (drawn.Edge("trailing").Points[^1][1] - drawn.Edge("leading").Points[^1][1]) * thickness[^1];
        return new FoilMeasures(StructuredWingMesh.MaxOuterPlanformSlope(source, half, cancellation), Round(tipChord / StructuredWingMesh.LargestChordMeters(source), 6),
            turn is { } metres ? Round(metres * 1000, 4) / 1000 : null, drawn.Tip == "rounded", Round(steepest, 4), Round(corner, 4),
            Round(thickness.Aggregate(Math.Min), 6), Round(thickness.Aggregate(Math.Max), 6), tipChord, Round(tipThickness * 1000, 4) / 1000);
    }

    /// <summary>The shortest stretch of the line over which its direction turns by the angle: 0 at a sharp corner, null where it never turns so far.</summary>
    private static double? TightestTurn((double X, double Y)[] line, double degrees)
    {
        int n = line.Length - 1;
        double[] direction = [.. Enumerable.Range(0, n).Select(i => Math.Atan2(line[i + 1].Y - line[i].Y, line[i + 1].X - line[i].X) / PlacementRule.RadiansPerDegree)];
        var along = new double[n + 1];
        for (int i = 0; i < n; i++) along[i + 1] = along[i] + Math.Sqrt(Math.Pow(line[i + 1].X - line[i].X, 2) + Math.Pow(line[i + 1].Y - line[i].Y, 2));
        if (direction.Any(double.IsNaN)) return double.NaN;
        double shortest = double.PositiveInfinity;
        for (int i = 0; i < n; i++)
            for (int j = i + 1; j < n && along[j] - along[i + 1] < shortest; j++)
                if (Math.Abs(direction[j] - direction[i]) >= degrees) shortest = along[j] - along[i + 1];
        return double.IsPositiveInfinity(shortest) ? null : shortest;
    }

    private static double Round(double value, int places) => Math.Round(value, places, MidpointRounding.AwayFromZero);
}
