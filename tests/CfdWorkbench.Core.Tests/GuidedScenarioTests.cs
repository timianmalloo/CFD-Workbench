using System.Globalization;
using System.Text;
using CfdWorkbench.Core.Assistant;
using static CfdWorkbench.Core.Tests.IdentityTests;

namespace CfdWorkbench.Core.Tests;

/// <summary>
/// W4 items 1, 3, 4 and 5 (track D) on <c>tests/fixtures/foil/guided-baseline-4.3.foil</c>. Expected values are committed literals
/// (rounded to what the UI shows) plus invariants that do not use the code under test: AR = b²/S from the estimate, ΔSpan = 0 and
/// ΔArea = 0 where held, the flat tip edge ≥ the minimum, the <c>corners</c> clause bytes unchanged under rail edits (H2, H5).
/// </summary>
internal static class GuidedScenarioTests
{
    internal static readonly string FixturePath = Path.Combine(PlacementTests.RepoRoot(), "tests", "fixtures", "foil", "guided-baseline-4.3.foil");
    private static readonly string ExamplePath = Path.Combine(PlacementTests.RepoRoot(), "src", "CfdWorkbench.Desktop", "Assets", "example.foil");
    private static readonly string Foil41Path = Path.Combine(PlacementTests.RepoRoot(), "docs", "examples", "foildsl", "foil-41-four-rail.foil");
    private const string Profile = "cfdw-dw-105";
    private static readonly StationGrid FastGrid = new(17, 201);

    internal static void Run()
    {
        Check("GuidedScenario_Fixture_IsTheSavePathOfExampleWithRoundedCorners_Header43", Fixture);
        Check("GuidedScenario_GAI04_RounderTip_CornerVerbs_95mmRefusedUseMax", RounderTip);
        Check("GuidedScenario_GAI05_Ar10_EachHoldPolicy_ArIsBSquaredOverS_HeldQuantityExact", AspectRatioTen);
        Check("GuidedScenario_GAI06_ProfileOverRange_SpanAreaArUnchanged", ProfileChange);
        Check("GuidedScenario_GAI07_SweepLeadingStraightenTrailing_SpanHeld_FlatEdgeAboveMin", SweepAndStraighten);
        Check("GuidedHeld_ArSpanSweep_CornerOutOfBounds_RefusedUseMax_AdmittedLeavesCornerBytes", HeldCorners);
        Check("GuidedFlatEdge_TipMinimumReadsFlatEdge_NotCornerChord", FlatEdge);
        Check("GuidedBytes_PlannerEqualsManualVerb_CornerShapeSpan_UndoRestores40And41Bases", Bytes);
    }

    /// <summary>The product path: open Assets/example.foil, Rounded corners (the 12 / 8 mm seed), the accepted bytes the app saves.</summary>
    internal static byte[] BaselineThroughSavePath()
    {
        using var session = new AuthoringSession { StationGrid = FastGrid };
        session.Open(File.ReadAllBytes(ExamplePath), Guid.NewGuid().ToString("D"), true);
        var outcome = session.SetTipCornerShape(Guid.NewGuid().ToString("D"), "radius");
        if (!outcome.Committed) throw new InvalidOperationException("corner shape refused: " + outcome.Code);
        return session.Snapshot().Source;
    }

    private static byte[] Baseline() => File.ReadAllBytes(FixturePath);

    private static GeometryEditOp Corner(string rail, double mm) =>
        new(GeometryEditOpKind.SetTipCornerRadius, null, null, null, "mm", null, null, null, null, Rail: rail, RadiusMm: mm);

    private static GeometryEditOp Dimension(DrivingDimension dimension, double target, string unit, ArHoldPolicy? hold) =>
        new(GeometryEditOpKind.SetDrivingDimension, null, null, null, unit, null, null, null, null, Dimension: dimension, TargetValue: target, HoldPolicy: hold);

    private static GeometryEditOp Sweep(string rail, double deg, double? straighten = null) =>
        new(GeometryEditOpKind.AdjustRailSweep, null, null, null, "deg", null, null, null, null, Rail: rail, SweepDeltaDeg: deg, StraightenFactor: straighten);

    private static GeometryEditDraftSpec Draft(params GeometryEditOp[] ops) => new("guided-test", "rev-base", ops, [], false, true, null);

    private static CadEditPreview Preview(byte[] bytes, params GeometryEditOp[] ops)
    {
        var preview = GuidedAssistantCompiler.Preview(bytes, "rev-base", Draft(ops));
        if (preview.Succeeded) Commits(bytes, preview.CandidateSourceBytes!);
        return preview;
    }

    // Review B3: what the preview admits, the commit admits; the committed bytes are the previewed bytes.
    private static void Commits(byte[] basis, byte[] candidate)
    {
        using var session = new AuthoringSession { StationGrid = FastGrid };
        session.Open(basis, Guid.NewGuid().ToString("D"), true);
        session.CommitAssistantEdit(Guid.NewGuid().ToString("D"), session.Snapshot().AcceptedId, candidate);
        Must(session.Snapshot().Source.AsSpan().SequenceEqual(candidate), "committed bytes are the previewed bytes");
    }

    // A literal shown to the given decimals; prints the observed value so a reviewer can see it in the log.
    private static void Lit(string name, double expected, double actual, int decimals)
    {
        string text = actual.ToString("F" + decimals, CultureInfo.InvariantCulture);
        Console.WriteLine($"GUIDED-VALUE {name} {text}");
        if (text != expected.ToString("F" + decimals, CultureInfo.InvariantCulture))
            throw new InvalidOperationException($"{name}: expected {expected.ToString("F" + decimals, CultureInfo.InvariantCulture)}; actual {text}");
    }

    private static string RailLines(byte[] bytes) => string.Join("\n", Encoding.UTF8.GetString(bytes).Split('\n')
        .Where(line => line.TrimStart().StartsWith("leading", StringComparison.Ordinal) || line.TrimStart().StartsWith("trailing", StringComparison.Ordinal) ||
                       line.TrimStart().StartsWith("half_span", StringComparison.Ordinal)));

    private static string CornersClause(byte[] bytes) =>
        Encoding.UTF8.GetString(bytes).Split('\n').Single(line => line.TrimStart().StartsWith("corners", StringComparison.Ordinal));

    private static void Invariants(WingEstimates e, byte[] bytes)
    {
        double ar = e.SpanMeters * e.SpanMeters / e.AreaSquareMeters;
        if (!(Math.Abs(ar - e.AspectRatio) <= 1e-9 * ar)) throw new InvalidOperationException($"AR {e.AspectRatio} is not b²/S {ar}");
        double flat = GuidedEditCompiler.TipFlatEdgeMeters(bytes), min = TipChord.MinimumMeters(e.RootChordMeters);
        if (!(flat >= min)) throw new InvalidOperationException($"flat tip edge {flat} under the minimum {min}");
    }

    private static void Fixture()
    {
        byte[] fixture = Baseline();
        Equal(true, Encoding.UTF8.GetString(fixture).StartsWith("foildsl \"4.3\"\n", StringComparison.Ordinal));
        Equal(true, fixture.AsSpan().SequenceEqual(BaselineThroughSavePath()));
        var e = GuidedEditCompiler.Estimates(fixture);
        Lit("baseline.span_mm", 900.0, e.SpanMeters * 1000, 1);
        Lit("baseline.area_cm2", 1079.1, e.AreaSquareMeters * 1e4, 1);
        Lit("baseline.ar", 7.51, e.AspectRatio, 2);
        Lit("baseline.root_mm", 120.0, e.RootChordMeters * 1000, 1);
        Lit("baseline.flat_mm", 98.79, GuidedEditCompiler.TipFlatEdgeMeters(fixture) * 1000, 2);
        Lit("baseline.min_mm", 5.00, TipChord.MinimumMeters(e.RootChordMeters) * 1000, 2);
        Invariants(e, fixture);
    }

    private static void RounderTip()
    {
        byte[] baseline = Baseline();
        var preview = Preview(baseline, Corner("leading", 24), Corner("trailing", 10));
        Equal(true, preview.Succeeded);
        Equal("4.3", preview.CandidateFoilDslVersion);
        var before = preview.BeforeEstimates!; var after = preview.AfterEstimates!;
        Equal(before.SpanMeters, after.SpanMeters);
        Lit("gai04.area_cm2", 1077.0, after.AreaSquareMeters * 1e4, 1);
        Lit("gai04.ar", 7.52, after.AspectRatio, 2);
        Lit("gai04.flat_mm", 83.94, GuidedEditCompiler.TipFlatEdgeMeters(preview.CandidateSourceBytes!) * 1000, 2);
        Equal("24.0", preview.DiffRows.Single(r => r.Field == "Leading tip corner").AfterValue);
        Equal(GuidedDiffBadge.Stated, preview.DiffRows.Single(r => r.Field == "Leading tip corner").Badge);
        Equal(GuidedDiffBadge.Preserved, preview.DiffRows.Single(r => r.Field == "Span").Badge);
        Invariants(after, preview.CandidateSourceBytes!);

        var refused = Preview(baseline, Corner("leading", 95));
        Equal(false, refused.Succeeded);
        Equal("DSL-TIP-CORNER-BOUNDS", refused.ErrorCode);
        Lit("gai04.max_le_mm", 42.4, refused.MaxFeasibleLimitMm!.Value, 1);
        Equal(refused.MaxFeasibleLimitMm, refused.RepairDraft!.Operations[0].RadiusMm);
        Equal(true, Preview(baseline, refused.RepairDraft.Operations.ToArray()).Succeeded);
        Equal(null, refused.CandidateSourceBytes);
    }

    private static void AspectRatioTen()
    {
        byte[] baseline = Baseline();
        var before = GuidedEditCompiler.Estimates(baseline);
        string corners = CornersClause(baseline);
        foreach (var hold in Enum.GetValues<ArHoldPolicy>())
        {
            var preview = Preview(baseline, Dimension(DrivingDimension.AspectRatio, 10, "ratio", hold));
            Equal(true, preview.Succeeded);
            var after = preview.AfterEstimates!;
            if (!(Math.Abs(after.AspectRatio - 10) <= 1e-3)) throw new InvalidOperationException($"{hold}: AR {after.AspectRatio}");
            Invariants(after, preview.CandidateSourceBytes!);
            Equal(corners, CornersClause(preview.CandidateSourceBytes!));
            Equal(3, preview.HoldPolicyOptions.Count);
            string key = "gai05." + hold;
            var (span, area, rootChord, flat) = hold switch
            {
                ArHoldPolicy.HoldSpan => (900.0, 810.0, 90.1, 68.89),
                ArHoldPolicy.HoldArea => (1038.8, 1079.1, 104.0, 82.75),
                _ => (1199.2, 1438.1, 120.0, 98.79)
            };
            Lit(key + ".span_mm", span, after.SpanMeters * 1000, 1);
            Lit(key + ".area_cm2", area, after.AreaSquareMeters * 1e4, 1);
            Lit(key + ".root_mm", rootChord, after.RootChordMeters * 1000, 1);
            Lit(key + ".flat_mm", flat, GuidedEditCompiler.TipFlatEdgeMeters(preview.CandidateSourceBytes!) * 1000, 2);
            switch (hold)
            {
                case ArHoldPolicy.HoldSpan: Equal(before.SpanMeters, after.SpanMeters); break;
                case ArHoldPolicy.HoldArea:
                    if (!(Math.Abs(after.AreaSquareMeters - before.AreaSquareMeters) <= 1e-8)) throw new InvalidOperationException("area not held"); break;
                default:
                    if (!(Math.Abs(after.RootChordMeters - before.RootChordMeters) <= 1e-12)) throw new InvalidOperationException("root chord not held"); break;
            }
        }
    }

    private static void ProfileChange()
    {
        byte[] baseline = Baseline();
        var op = new GeometryEditOp(GeometryEditOpKind.TuneSectionProfile, null, null, null, null, Profile, null, null, null, EtaStart: 0, EtaEnd: 1, HoldSpanAndAr: true);
        var preview = Preview(baseline, op);
        Equal(true, preview.Succeeded);
        var before = preview.BeforeEstimates!; var after = preview.AfterEstimates!;
        Equal(before.SpanMeters, after.SpanMeters);
        Equal(before.AreaSquareMeters, after.AreaSquareMeters);
        Equal(before.AspectRatio, after.AspectRatio);
        Equal(false, preview.CandidateSourceBytes!.AsSpan().SequenceEqual(baseline));
        Equal(RailLines(baseline), RailLines(preview.CandidateSourceBytes!));
        Lit("gai06.thickness_ratio", 0.1200, after.MaxThicknessRatio, 4);
        Equal(1, preview.Disclosures.Count);
    }

    private static void SweepAndStraighten()
    {
        byte[] baseline = Baseline();
        var preview = Preview(baseline, Sweep("leading", 6.5), Sweep("trailing", 8.5, 0.72));
        Equal(true, preview.Succeeded);
        var before = preview.BeforeEstimates!; var after = preview.AfterEstimates!;
        Equal(before.SpanMeters, after.SpanMeters);
        Equal(CornersClause(baseline), CornersClause(preview.CandidateSourceBytes!));
        Invariants(after, preview.CandidateSourceBytes!);
        Lit("gai07.area_cm2", 1149.0, after.AreaSquareMeters * 1e4, 1);
        Lit("gai07.ar", 7.05, after.AspectRatio, 2);
        Lit("gai07.flat_mm", 114.63, GuidedEditCompiler.TipFlatEdgeMeters(preview.CandidateSourceBytes!) * 1000, 2);
    }

    // A baseline whose leading corner is at the largest radius that fits, so any edit that shortens the tip chord pushes it out.
    private static byte[] TightCorner()
    {
        var refused = Preview(Baseline(), Corner("leading", 400));
        return Preview(Baseline(), refused.RepairDraft!.Operations.ToArray()).CandidateSourceBytes!;
    }

    private static void HeldCorners()
    {
        byte[] tight = TightCorner();
        (string Name, GeometryEditOp Op, double UseMm)[] edits =
        [
            ("ar", Dimension(DrivingDimension.AspectRatio, 5, "ratio", ArHoldPolicy.HoldRootChord), 28.1),
            ("span", Dimension(DrivingDimension.Span, 0.6, "m", ArHoldPolicy.HoldRootChord), 28.2),
            ("sweep", Sweep("leading", 10), 30.4),
        ];
        foreach (var (name, op, useMm) in edits)
        {
            var refused = Preview(tight, op);
            Equal("DSL-TIP-CORNER-BOUNDS", refused.ErrorCode);
            Equal(null, refused.CandidateSourceBytes);
            Lit("held." + name + ".use_mm", useMm, refused.MaxFeasibleLimitMm!.Value, 1);
            Equal(true, refused.ErrorMessage!.Contains("Use " + useMm.ToString("0.0", CultureInfo.InvariantCulture) + " mm", StringComparison.Ordinal));
            Equal(GeometryEditOpKind.SetTipCornerRadius, refused.RepairDraft!.Operations[0].Kind);
            Equal(useMm, refused.RepairDraft.Operations[0].RadiusMm);
            Equal(true, Preview(tight, refused.RepairDraft.Operations.ToArray()).Succeeded);
        }
        // Admitted AR, hold and sweep edits on the baseline keep the stored radii byte for byte (held, never scaled).
        byte[] baseline = Baseline();
        foreach (var op in new[] { Dimension(DrivingDimension.AspectRatio, 9, "ratio", ArHoldPolicy.HoldSpan),
                     Dimension(DrivingDimension.Area, 0.08, "m2", ArHoldPolicy.HoldRootChord), Sweep("trailing", -3) })
        {
            var preview = Preview(baseline, op);
            Equal(true, preview.Succeeded);
            Equal(CornersClause(baseline), CornersClause(preview.CandidateSourceBytes!));
        }
    }

    private static void FlatEdge()
    {
        byte[] baseline = Baseline();
        double flat = GuidedEditCompiler.TipFlatEdgeMeters(baseline);
        // WingEstimates.Chord(def, 1) reads the effective edge on 4.3 (TipCornerMath.Edge), so it equals the flat edge; the corner
        // chord is the authored rails' tip points, which a port that reads the rails would take.
        double cornerChord = TipCornerMath.CornerChordMeters(FoilSource.Parse(baseline).Definition!);
        Lit("flat.wingestimates_chord_mm", 98.79, WingEstimates.ChordMeters(baseline, 1) * 1000, 2);
        Lit("flat.flat_mm", 98.79, flat * 1000, 2);
        Lit("flat.corner_chord_mm", 120.00, cornerChord * 1000, 2);
        if (!(cornerChord - flat > 1e-3)) throw new InvalidOperationException("the fixture must separate the flat edge from the corner chord by > 1 mm");
        var preview = Preview(baseline, Dimension(DrivingDimension.AspectRatio, 10, "ratio", ArHoldPolicy.HoldRootChord));
        var option = preview.HoldPolicyOptions.Single(o => o.Policy == ArHoldPolicy.HoldRootChord);
        Lit("flat.option_hold_root_mm", 98.79, option.TipFlatEdgeMeters * 1000, 2);
        Equal(flat.ToString("F5", CultureInfo.InvariantCulture), (option.TipFlatEdgeMeters).ToString("F5", CultureInfo.InvariantCulture));
        Equal((flat * 1000).ToString("0.0", CultureInfo.InvariantCulture), preview.DiffRows.Single(r => r.Field == "Tip chord (flat edge)").BeforeValue);
    }

    private static void Bytes()
    {
        try { BytesCore(); }
        catch (ContractError error) { throw new InvalidOperationException("step " + step + ": " + error.Code + " " + error.Reason); }
    }

    private static string step = "";

    private static void BytesCore()
    {
        byte[] baseline = Baseline();
        step = "corner";
        Must(SameAsVerb(baseline, Draft(Corner("leading", 20)), s => s.SetTipCornerRadius(Guid.NewGuid().ToString("D"), "leading", 0.020).Committed));
        step = "shape";
        Must(SameAsVerb(baseline, Draft(new GeometryEditOp(GeometryEditOpKind.SetTipCornerShape, null, null, null, null, null, null, null, null, CornerShape: "round")),
            s => s.SetTipCornerShape(Guid.NewGuid().ToString("D"), "round").Committed));
        step = "span";
        Must(SameAsVerb(baseline, Draft(Dimension(DrivingDimension.Span, 0.95, "m", null)),
            s => { s.ApplyDimension(Guid.NewGuid().ToString("D"), new DimensionCommand("span", "950")); return true; }));
        // 4.0 and 4.1 bases: the planned corner bytes commit as one step, and one Undo gives back the base bytes, header included.
        foreach (string path in new[] { ExamplePath, Foil41Path })
        {
            byte[] basis = File.ReadAllBytes(path);
            step = path;
            using var session = new AuthoringSession { StationGrid = FastGrid };
            session.Open(basis, Guid.NewGuid().ToString("D"), true);
            byte[] opened = session.Snapshot().Source;
            string baseId = session.Snapshot().AcceptedId;
            var plan = AssistantEditPlanner.Plan(opened, Draft(new GeometryEditOp(GeometryEditOpKind.SetTipCornerShape, null, null, null, null, null, null, null, null, CornerShape: "radius")) with { BaseAcceptedId = baseId });
            Must(plan.Admitted, path + ": planner refused " + plan.RefusalCode);
            Must(Encoding.UTF8.GetString(plan.Bytes).StartsWith("foildsl \"4.3\"", StringComparison.Ordinal), path + ": planned header");
            session.CommitAssistantEdit(Guid.NewGuid().ToString("D"), baseId, plan.Bytes);
            Must(session.Snapshot().Source.AsSpan().SequenceEqual(plan.Bytes), path + ": committed bytes are the planned bytes");
            session.Undo(Guid.NewGuid().ToString("D"));
            Must(session.Snapshot().Source.AsSpan().SequenceEqual(opened), path + ": undo restores the opened bytes");
            Must(Encoding.UTF8.GetString(session.Snapshot().Source).StartsWith(path == ExamplePath ? "foildsl \"4.0\"" : "foildsl \"4.1\"", StringComparison.Ordinal), path + ": base header");
        }
    }

    private static void Must(bool condition, string what = "the manual verb changed nothing")
    {
        if (!condition) throw new InvalidOperationException(what);
    }

    // The planner's bytes on the base equal the bytes the manual verb commits on the same base (ADR-0002, H4).
    private static bool SameAsVerb(byte[] basis, GeometryEditDraftSpec draft, Func<AuthoringSession, bool> verb)
    {
        using var session = new AuthoringSession { StationGrid = FastGrid };
        session.Open(basis, Guid.NewGuid().ToString("D"), true);
        var plan = AssistantEditPlanner.Plan(session.Snapshot().Source, draft);
        if (!plan.Admitted) throw new InvalidOperationException("planner refused: " + plan.RefusalCode);
        if (!verb(session)) throw new InvalidOperationException("the manual verb refused");
        byte[] manual = session.Snapshot().Source;
        if (!manual.AsSpan().SequenceEqual(plan.Bytes))
            throw new InvalidOperationException($"planner bytes ({plan.Bytes.Length}) differ from the verb's ({manual.Length})");
        return !plan.Bytes.AsSpan().SequenceEqual(basis);
    }
}
