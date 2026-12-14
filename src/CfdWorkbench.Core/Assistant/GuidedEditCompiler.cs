using System.Globalization;

namespace CfdWorkbench.Core.Assistant;

/// <summary>
/// The guided ops of <see cref="AssistantEditPlanner"/> on FoilDSL 4.3 (Ruling 311): each is a pure function from bytes to bytes, or a
/// <see cref="ContractError"/> that leaves the base. Corner ops take the manual verbs' own plan and patch
/// (<see cref="AuthoringSession.PlanCornerBytes"/>), and a span edit is the manual span verb's patch, so the planner's bytes are the
/// verb's bytes (ADR-0002). Rail edits (driving dimensions, sweep) never touch the <c>corners</c> clause: stored radii are held in
/// metres (Q3); a radius that no longer fits is refused <c>DSL-TIP-CORNER-BOUNDS</c> with the largest that fits, and the tip-chord
/// minimum reads the flat tip edge (Ruling 93, <see cref="AuthoringSession.TipChordMeters"/>), never the corner chord.
/// </summary>
internal static class GuidedEditCompiler
{
    internal const string HoldPolicyInvalidCode = "AI-HOLD-POLICY-INVALID";
    internal const string LimitKey = "LimitMeters";
    internal const string RailKey = "Rail";

    // Secant solves stop when the residual is under these (AR is shown to 0.01, area to 0.1 cm²) or after this many steps.
    private const double AspectTolerance = 1e-4, AreaTolerance = 1e-8;
    private const int SolveSteps = 12;
    // Halvings of one secant step toward the last point that fits (review M3): 2^-30 of a step is below any shown digit.
    private const int DampSteps = 30;

    internal static (byte[] Bytes, string Detail) Apply(byte[] bytes, GeometryEditOp op) => op.Kind switch
    {
        GeometryEditOpKind.SetTipCornerRadius => (AuthoringSession.PlanCornerBytes(bytes, op.Rail, Required(op.RadiusMm) / 1000.0, null),
            $"{op.Rail} tip corner radius {Mm(Required(op.RadiusMm) / 1000.0)}"),
        GeometryEditOpKind.SetTipCornerShape => (AuthoringSession.PlanCornerBytes(bytes, null, 0, op.CornerShape ?? ""), $"tip corners {op.CornerShape}"),
        GeometryEditOpKind.SetTipCap => (FoilSource.PatchTipCap(bytes, op.TipMode ?? "", op.CapRatio), $"tip cap {op.TipMode}"),
        GeometryEditOpKind.SetDrivingDimension => (SetDimension(bytes, op), DimensionDetail(op)),
        GeometryEditOpKind.SetChordDimension => (
            ChordBytes(bytes, op.ChordKind ?? throw new ContractError("DSL-TARGET", "The chord edit has no target chord. Nothing changed."), Required(op.TargetValue)),
            $"{(op.ChordKind == "root-chord" ? "root chord" : "tip chord")} {Mm(Required(op.TargetValue))}"),
        GeometryEditOpKind.AdjustRailSweep => (AdmitRailEdit(SweepBytes(bytes, op)),
            $"{op.Rail} edge tip moved {(Required(op.SweepDeltaDeg) >= 0 ? "aft" : "forward")} by tan({Required(op.SweepDeltaDeg).ToString("0.##", CultureInfo.InvariantCulture)} deg) of the half span"),
        GeometryEditOpKind.TuneSectionProfile => (ProfileBytes(bytes, op), $"section {op.ProfileId} from {Pct(op.EtaStart)} to {Pct(op.EtaEnd)}"),
        _ => throw new ContractError("AI-OP-UNSUPPORTED", $"Unsupported edit '{op.Kind}'. Nothing changed.")
    };

    /// <summary>The flat tip edge the tip-chord minimum reads (Ruling 93): the corner chord less both corner blends.</summary>
    internal static double TipFlatEdgeMeters(byte[] bytes) => AuthoringSession.TipChordMeters(Definition(bytes));

    /// <summary>
    /// Evaluates <c>root-chord</c> or <c>tip-chord</c> via <see cref="ChordDimension.Evaluate"/> and enforces
    /// <see cref="AdmitRailEdit"/> (<c>TipChord.MinimumMeters</c> and <c>DSL-TIP-CORNER-BOUNDS</c> with <c>LimitKey</c>/<c>RailKey</c>)
    /// so preview/planning never admits a chord that <c>Commit</c> would refuse.
    /// </summary>
    internal static byte[] ChordBytes(byte[] bytes, string chordKind, double targetMeters)
    {
        if (!double.IsFinite(targetMeters) || targetMeters <= 0)
            throw new ContractError(TipChord.RefusalCode, "Chord target must be positive. Nothing changed.");

        string mmText = (targetMeters * 1000.0).ToString("0.###", CultureInfo.InvariantCulture);
        byte[] patched;
        try
        {
            (_, patched) = ChordDimension.Evaluate(bytes, new DimensionCommand(chordKind, mmText));
        }
        catch (ContractError error) when (chordKind == "tip-chord" &&
                                          error.Code is "DSL-NOT-ASSESSED" or TipCornerMath.BoundsCode &&
                                          !error.Data.Contains(LimitKey))
        {
            var def = Definition(bytes);
            if (!def.Corners.IsSharp && !def.Corners.Round)
            {
                (_, byte[] cornerScaled) = ChordDimension.Evaluate(bytes, new DimensionCommand("corner-chord", mmText));
                AdmitRailEdit(cornerScaled);
            }
            throw;
        }

        byte[] admitted = AdmitRailEdit(patched);
        ChordDimension.RequireCertified(FoilSource.Parse(admitted));
        return admitted;
    }

    /// <summary>The ops a hold policy changes; the default is <see cref="ArHoldPolicy.HoldSpan"/> for aspect ratio and area, and the
    /// manual span verb's rule (<see cref="ArHoldPolicy.HoldRootChord"/>) for span.</summary>
    internal static ArHoldPolicy EffectivePolicy(GeometryEditOp op) => op.HoldPolicy ?? (op.Dimension == DrivingDimension.Span ? ArHoldPolicy.HoldRootChord : ArHoldPolicy.HoldSpan);

    // A solve step that puts a stored corner out of bounds fails inside the estimate, before the admission can name the largest
    // radius that fits; the first guess (no solve) is then admitted on its own so the refusal carries "Use <max> mm".
    private static byte[] SetDimension(byte[] bytes, GeometryEditOp op)
    {
        try { return AdmitRailEdit(DrivingDimensionBytes(bytes, op, Solve)); }
        catch (ContractError error) when (error.Code == TipCornerMath.BoundsCode && !error.Data.Contains(LimitKey))
        {
            AdmitRailEdit(DrivingDimensionBytes(bytes, op, (_, x0, _, _) => x0));
            throw;
        }
    }

    private static byte[] DrivingDimensionBytes(byte[] bytes, GeometryEditOp op, Solver Solve)
    {
        double target = Required(op.TargetValue);
        var before = Estimates(bytes);
        var policy = EffectivePolicy(op);
        return (op.Dimension, policy) switch
        {
            (DrivingDimension.AspectRatio, ArHoldPolicy.HoldSpan) =>
                ScaleChords(bytes, Solve(k => Estimates(ScaleChords(bytes, k)).AspectRatio - target, before.AspectRatio / target, AspectTolerance, anchor: 1.0)),
            (DrivingDimension.AspectRatio, ArHoldPolicy.HoldRootChord) =>
                Span(bytes, Solve(b => Estimates(Span(bytes, b)).AspectRatio - target, before.SpanMeters * target / before.AspectRatio, AspectTolerance, anchor: before.SpanMeters)),
            (DrivingDimension.AspectRatio, ArHoldPolicy.HoldArea) =>
                HoldArea(bytes, before.AreaSquareMeters,
                    Solve(b => Estimates(HoldArea(bytes, before.AreaSquareMeters, b, Solve)).AspectRatio - target,
                        Math.Sqrt(target * before.AreaSquareMeters), AspectTolerance, anchor: before.SpanMeters), Solve),
            (DrivingDimension.Span, ArHoldPolicy.HoldRootChord) => Span(bytes, target),
            (DrivingDimension.Span, ArHoldPolicy.HoldArea) => HoldArea(bytes, before.AreaSquareMeters, target, Solve),
            (DrivingDimension.Area, ArHoldPolicy.HoldSpan) =>
                ScaleChords(bytes, Solve(k => Estimates(ScaleChords(bytes, k)).AreaSquareMeters - target, target / before.AreaSquareMeters, AreaTolerance, anchor: 1.0)),
            (DrivingDimension.Area, ArHoldPolicy.HoldRootChord) =>
                Span(bytes, Solve(b => Estimates(Span(bytes, b)).AreaSquareMeters - target, before.SpanMeters * target / before.AreaSquareMeters, AreaTolerance, anchor: 1.0)),
            _ => throw new ContractError(HoldPolicyInvalidCode,
                $"{op.Dimension} can't be set while holding {Describe(policy)}. Choose another hold. Nothing changed.")
        };
    }

    // Span b with the area held: the span patch, then the chord scale that brings the area back.
    private static byte[] HoldArea(byte[] bytes, double area, double spanMeters, Solver Solve)
    {
        byte[] spanned = Span(bytes, spanMeters);
        // The span patch alone can put a stored corner out of bounds before the chords come back (review M3, HoldArea); the first guess
        // is then the planform law S ∝ b·c, k = b0 / b, so the refusal still reaches the admission that names "Use <max> mm".
        double guess;
        try { guess = area / Estimates(spanned).AreaSquareMeters; }
        catch (ContractError error) when (error.Code == TipCornerMath.BoundsCode && !error.Data.Contains(LimitKey))
        {
            guess = Estimates(bytes).SpanMeters / spanMeters;
        }
        return ScaleChords(spanned, Solve(k => Estimates(ScaleChords(spanned, k)).AreaSquareMeters - area, guess, AreaTolerance));
    }

    // The manual span verb's patch (AuthoringSession.ApplyDimension "span"): the text is millimetres to 0.001 mm.
    private static byte[] Span(byte[] bytes, double spanMeters) =>
        FoilSource.PatchSpan(bytes, (spanMeters * 1000.0).ToString("0.###", CultureInfo.InvariantCulture));

    // Every leading and trailing control value scaled by k about the root quarter chord: every chord scales by k, the span and the
    // corners clause do not change.
    private static byte[] ScaleChords(byte[] bytes, double k)
    {
        if (!double.IsFinite(k) || k <= 0) throw new ContractError(TipChord.RefusalCode, "The edit would close the chord. Nothing changed.");
        var leading = Channels.View(bytes, "leading", "Accepted", 0).Points;
        var trailing = Channels.View(bytes, "trailing", "Accepted", 0).Points;
        double leRoot = leading.MinBy(p => p.Eta)!.Ordinate, teRoot = trailing.MinBy(p => p.Eta)!.Ordinate;
        // About the root leading edge: it is the outline's datum and Geometry.Assess requires it at zero (Ruling 311 Q3 review B1).
        double reference = leRoot;
        var edits = leading.Select(p => ("leading", p.Id, reference + k * (p.Ordinate - reference)))
            .Concat(trailing.Select(p => ("trailing", p.Id, reference + k * (p.Ordinate - reference)))).ToList();
        return FoilSource.PatchControlValues(bytes, edits);
    }

    // A shear proportional to the span station moves the tip by halfSpan·tan(Δ) (positive is aft); then the edge relaxes toward the
    // straight line from its root value to its tip value by the straighten factor.
    private static byte[] SweepBytes(byte[] bytes, GeometryEditOp op)
    {
        string rail = op.Rail ?? throw new ContractError("DSL-TARGET", "The sweep edit has no edge. Nothing changed.");
        double shear = Math.Tan(Required(op.SweepDeltaDeg) * PlacementRule.RadiansPerDegree), straighten = op.StraightenFactor ?? 0;
        var points = Channels.View(bytes, rail, "Accepted", 0).Points;
        var sheared = points.Select(p => (p.Id, p.Eta, Value: p.Ordinate + p.SpanMeters * shear)).ToList();
        var root = sheared.MinBy(p => p.Eta);
        var tip = sheared.MaxBy(p => p.Eta);
        var edits = sheared.Select(p => (rail, p.Id, p.Value + straighten * (root.Value + (tip.Value - root.Value) * (p.Eta - root.Eta) / (tip.Eta - root.Eta) - p.Value))).ToList();
        // The root_mirror lock (Geometry.Assess: Points[0] == Points[1]) holds the root tangent; the second control value follows the root.
        if (Definition(bytes).Locks.Any(item => item.Kind == "root_mirror" && item.Channel.Text == rail))
            edits[1] = (rail, edits[1].Id, edits[0].Item3);
        return FoilSource.PatchControlValues(bytes, edits);
    }

    private static byte[] ProfileBytes(byte[] bytes, GeometryEditOp op)
    {
        string id = op.ProfileId ?? "";
        var entry = Catalog.Load().FirstOrDefault(e => string.Equals(e.Id, id, StringComparison.OrdinalIgnoreCase) && e.DisabledReason is null && e.Coordinates is not null)
            ?? throw new ContractError("AI-OP-UNSUPPORTED", $"Section '{id}' is not in the catalog the assistant can place. Use the section editor. Nothing changed.");
        double start = Required(op.EtaStart), end = Required(op.EtaEnd);
        var definition = Definition(bytes);
        int[] stations = Enumerable.Range(0, definition.Assignments.Length)
            .Where(i => definition.Assignments[i].Eta >= start - AssistantEditPlanner.EtaTolerance && definition.Assignments[i].Eta <= end + AssistantEditPlanner.EtaTolerance).ToArray();
        if (stations.Length == 0)
            throw new ContractError("AI-NO-STATION-AT-ETA", $"There is no station from {Pct(start)} to {Pct(end)} of the span. Add one first. Nothing changed.");
        var step = new SectionStep.Replace(new ReplaceSource.Coordinates(entry.Designation, new Provenance("gen:" + entry.Id, false), entry.Coordinates!), ReplaceScope.Draft);
        // One replace per profile the range uses: when every station that profile serves falls inside [start, end], replace at shared
        // scope; otherwise make the targeted station(s) independent first so single-station / tip-only section swaps succeed cleanly.
        foreach (var group in stations.GroupBy(i => definition.Assignments[i].Profile))
        {
            int serving = definition.Assignments.Count(a => a.Profile == group.Key);
            if (serving == group.Count())
            {
                bytes = SectionReplace.Patch(bytes, group.First(), SectionScope.Shared, step).Bytes;
            }
            else
            {
                foreach (int stationIndex in group)
                {
                    var curDef = Definition(bytes);
                    string profileName = curDef.Profiles[curDef.Assignments[stationIndex].Profile].Name;
                    bytes = FoilSource.MakeIndependent(bytes, profileName, stationIndex).Source;
                    bytes = SectionReplace.Patch(bytes, stationIndex, SectionScope.Independent, step).Bytes;
                }
            }
        }
        return bytes;
    }

    /// <summary>A rail edit's admission: every stored corner still fits (else <c>DSL-TIP-CORNER-BOUNDS</c> with the largest radius that
    /// does), and the flat tip edge meets the minimum tip chord (else <c>DSL-TIP-CHORD-MIN</c>).</summary>
    private static byte[] AdmitRailEdit(byte[] next)
    {
        var definition = Definition(next);
        var corners = definition.Corners;
        if (!corners.IsSharp && !corners.Round)
        {
            try { TipCornerMath.Effective(definition); }
            catch (ContractError error) when (error.Code == TipCornerMath.BoundsCode)
            {
                string? rail = new[] { "leading", "trailing" }.FirstOrDefault(r =>
                    TipCornerMath.MaxRadiusMeters(definition, r) is var max && max > 0 && corners.For(r) > max);
                if (rail is null)
                    throw new ContractError(TipCornerMath.BoundsCode, "The tip corners would no longer fit. Keep the outline. Nothing changed.");
                double limit = TipCornerMath.MaxRadiusMeters(definition, rail);
                var refusal = new ContractError(TipCornerMath.BoundsCode,
                    $"The {rail} tip corner ({Mm(corners.For(rail))}) would no longer fit. Use {Mm(Math.Floor(limit * 1e4) / 1e4)}, or keep the outline. Nothing changed.");
                refusal.Data[LimitKey] = limit;
                refusal.Data[RailKey] = rail;
                throw refusal;
            }
        }
        double root = TipCornerMath.RootChordMeters(definition);
        double flat = AuthoringSession.TipChordMeters(definition);
        if (flat < TipChord.MinimumMeters(root) - 1e-9)
            throw new ContractError(TipChord.RefusalCode, TipChord.RefusalReason(root));
        return next;
    }

    // A secant solve. A step that crosses a stored corner's bound is damped, halved toward the last point that fits, so an overshoot
    // never abandons a reachable target (review M3). That holds for the first guess too: the planform law ignores the corner area and
    // overshoots toward the failing side, so a first guess past the bound is halved toward the anchor, the current geometry, which
    // fits (re-review finding 1). With no anchor, or when the halving cannot fit, the refusal escapes and SetDimension names its limit.
    // A solve whose last step had to be damped is pressed against the bound and refused as one; any other miss is AI-SOLVE (finding 2).
    internal static double Solve(Func<double, double> residual, double x0, double tolerance, double? anchor = null)
    {
        double? start = Fits(residual, x0);
        for (int half = 0; start is null && anchor is { } fits && half < DampSteps; half++)
        {
            x0 += (fits - x0) / 2;
            start = Fits(residual, x0);
        }
        double f0 = start ?? throw CornerBound();
        if (Math.Abs(f0) < tolerance) return x0;
        bool bounded = false;
        double x1 = x0 * 1.01;
        double? f1 = Fits(residual, x1) ?? Fits(residual, x1 = x0 * 0.99);
        if (f1 is not { } first) throw CornerBound();
        double fx1 = first;
        for (int step = 0; step < SolveSteps; step++)
        {
            if (Math.Abs(fx1) < tolerance) return x1;
            if (fx1 == f0) break;
            double x2 = x1 - fx1 * (x1 - x0) / (fx1 - f0);
            double? f2 = Fits(residual, x2);
            bounded = false;
            for (int half = 0; f2 is null && half < DampSteps; half++)
            {
                bounded = true;
                x2 = x1 + (x2 - x1) / 2;
                f2 = Fits(residual, x2);
            }
            if (f2 is not { } next) throw CornerBound();
            (x0, f0, x1, fx1) = (x1, fx1, x2, next);
        }
        if (Math.Abs(fx1) < tolerance) return x1;
        throw bounded ? CornerBound() : new ContractError("AI-SOLVE", "The target could not be reached with this hold. Nothing changed.");
    }

    // The residual at x, or null when a stored corner no longer fits there (the estimate refuses before any limit is named).
    private static double? Fits(Func<double, double> residual, double x)
    {
        try { return residual(x); }
        catch (ContractError error) when (error.Code == TipCornerMath.BoundsCode && !error.Data.Contains(LimitKey)) { return null; }
    }

    private static ContractError CornerBound() =>
        new(TipCornerMath.BoundsCode, "The tip corners would no longer fit at this target. Keep the outline. Nothing changed.");

    /// <summary>The quarter-chord sweep in degrees, root to tip, from the rails' end control values (clamped, so the curve's ends):
    /// x_qc = LE + (TE - LE) / 4 at the root and at the tip, over the tip's span station (review M5).</summary>
    internal static double QuarterChordSweepDeg(byte[] bytes)
    {
        var leading = Channels.View(bytes, "leading", "Accepted", 0).Points;
        var trailing = Channels.View(bytes, "trailing", "Accepted", 0).Points;
        var (leRoot, leTip) = (leading.MinBy(p => p.Eta)!, leading.MaxBy(p => p.Eta)!);
        var (teRoot, teTip) = (trailing.MinBy(p => p.Eta)!, trailing.MaxBy(p => p.Eta)!);
        double root = leRoot.Ordinate + (teRoot.Ordinate - leRoot.Ordinate) / 4, tip = leTip.Ordinate + (teTip.Ordinate - leTip.Ordinate) / 4;
        return Math.Atan2(tip - root, leTip.SpanMeters - leRoot.SpanMeters) / PlacementRule.RadiansPerDegree;
    }

    internal static WingEstimates Estimates(byte[] bytes) => WingEstimates.From(bytes, "guided", 0);

    private static Definition Definition(byte[] bytes) => FoilSource.Parse(bytes).Definition ?? throw new ContractError("DSL-PATCH");

    private static double Required(double? value) =>
        value is { } v && double.IsFinite(v) ? v : throw new ContractError("DSL-UNIT", "The edit has no value. Nothing changed.");

    private static string DimensionDetail(GeometryEditOp op) =>
        $"{op.Dimension} set to {Required(op.TargetValue).ToString("G6", CultureInfo.InvariantCulture)} {op.Unit}, holding {Describe(EffectivePolicy(op))}";

    private static string Describe(ArHoldPolicy policy) => policy switch
    {
        ArHoldPolicy.HoldSpan => "the span",
        ArHoldPolicy.HoldArea => "the area",
        _ => "the root chord"
    };

    internal static string Mm(double meters) => (meters * 1000.0).ToString("0.0", CultureInfo.InvariantCulture) + " mm";

    private static string Pct(double? eta) => ((eta ?? 0) * 100).ToString("0.##", CultureInfo.InvariantCulture) + " %";
}

/// <summary>A one-variable solve: the residual, the first guess, the tolerance, and a point known to fit (the current geometry), if any.</summary>
internal delegate double Solver(Func<double, double> residual, double x0, double tolerance, double? anchor = null);
