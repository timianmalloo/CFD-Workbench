using CfdWorkbench.Core;
using CfdWorkbench.Core.CfdRun;
using Xunit;

namespace CfdWorkbench.Core.Tests;

/// <summary>The card after a mesh that failed or is off the drawing (FR-375, docs/design/foil-classes.md sections 7 and 8). They are xunit tests of their own.</summary>
public class MeshCardTests
{
    private static readonly FoilMeasures Plain = new(0.1, 0.6, 0, false, 1.3, 0, 0.12, 0.12, 0.072, 0.00864);
    private static readonly MeshGateOptions Structured = new(WallTreatmentKind.WallResolved, MeshKind.Structured, FieldIsStationary: false);
    private static MeshMetrics Good => CfdRunModelTests.GoodMetrics() with { MinStructuredDeterminant = 0.5, MeanStructuredDeterminant = 0.9 };

    /// <summary>One foil of each class, and one that has each trouble beside a cornered tip.</summary>
    private static readonly (string Class, FoilMeasures Foil)[] One =
    [
        (FoilClassRule.FrontCorner, Plain with { FrontCornerDeg = 9 }), (FoilClassRule.ClosingTip, new(5, 0.04, 0.004, false, 5, 0, 0.1, 0.11, 0.006, 0.0006)),
        (FoilClassRule.CorneredTip, Plain with { OutlineSlope = 2.5 }), (FoilClassRule.RoundedCap, Plain with { RoundedCap = true }), (FoilClassRule.SteepWinglet, Plain with { FrontAngleDeg = 70 }),
        (FoilClassRule.ThinSection, Plain with { LeastThickness = 0.07, TipThicknessMeters = 0.005 }), (FoilClassRule.ThickSection, Plain with { GreatestThickness = 0.18 }),
        (FoilClassRule.Winglet, Plain with { FrontAngleDeg = 45 }), (FoilClassRule.PlainTip, Plain)
    ];

    /// <summary>The edit that a drawn foil of this class has when it was tried and held (FoilClassTests tries them).</summary>
    private static string? EditOf(string foilClass) => foilClass switch
    {
        FoilClassRule.FrontCorner => FoilEdit.SmoothCrest, FoilClassRule.RoundedCap => FoilEdit.OpenTip, FoilClassRule.SteepWinglet or FoilClassRule.Winglet => FoilEdit.LowerAngle,
        FoilClassRule.ThinSection => FoilEdit.Thicker, FoilClassRule.ThickSection => FoilEdit.Thinner, _ => null
    };

    private static CfdShapeDeviation Off(double metres, string region = WingShapeDeviation.TrailingEdge) =>
        new(WingShapeDeviation.StructuredMesher, 5, true, null, [new CfdShapeRegion(region, metres, null, 1, 1)], 1);

    private static CfdRunRecord Run(string? code, FoilMeasures foil, MeshGateResult? gate = null, CfdCellLean? lean = null, CfdShapeDeviation? shape = null, string reason = "x")
    {
        var session = new AuthoringSession();
        session.Open(FoilSource.NewDefault(), Guid.NewGuid().ToString("D"), true);
        var done = CfdRunEnvelopeTests.MakeCompletedCfdRun(session);
        var known = FoilClassRule.Of(foil);
        known = known with { Edit = EditOf(known.Class) };
        bool proven = FoilClassRule.ProvenMesher(known) == WingShapeDeviation.StructuredMesher;
        return done with
        {
            MeshGate = gate, FoilClass = known, MeshChoice = new(WingShapeDeviation.StructuredMesher, proven ? CfdMeshChoice.ByClass : CfdMeshChoice.ByPerson, proven, 1.4e-6), CellLean = lean, ShapeDeviation = shape,
            Events = code is null ? done.Events : [done.Events[0], done.Events[1] with { State = CfdRunState.Failed, Code = code, Reason = reason }]
        };
    }

    private static MeshCard Card(CfdRunRecord run) => MeshCards.Of(run, run.FoilClass, run.ShapeDeviation) ?? throw new InvalidOperationException("no card");

    private static MeshGateResult Gate(MeshMetrics m, MeshGateOptions? o = null) => MeshGateEvaluator.EvaluateMeshGate(m, o ?? Structured);

    /// <summary>The gate is made to give each of its reasons, measured bad and missing. Each has its own words, and a missing one names no fault.</summary>
    [Fact]
    public void EveryReasonOfTheGate_HasWords_MeasuredAndMissing()
    {
        var still = new MeshGateOptions(WallTreatmentKind.WallResolved, MeshKind.Structured, FieldIsStationary: true);
        var walls = new MeshGateOptions(WallTreatmentKind.WallFunction, MeshKind.UnstructuredOpenFoam, FieldIsStationary: true);
        var none = double.NaN;
        var tip = new RegionLayerCoverage("tip", 3, 0.5, 0.5, 10);
        var geometry = new WingGeometryDeviation(1, 1, 0.02, 0.001);
        MeshGateFailure[] bad =
        [
            .. Gate(Good with { MinCellVolume = -1e-12, InvalidFaces = 3, ZeroAreaFaces = 1, OpenCells = 2, FailedCheckMeshCount = 2, FailedCheckNames = ["Error in face tets", "Concave cells (using face planes)"],
                MaxNonOrthogonalityDeg = 75, MaxInternalSkewness = 5, MaxBoundarySkewness = 25, MinStructuredDeterminant = 0.1, MeanStructuredDeterminant = 0.2, UpstreamChords = 5, DownstreamChords = 10,
                LayerExpansionRatio = 1.5, LayerCoverage20PlusFraction = 0.5, LayerCoverage10PlusFraction = 0.9, RegionCoverage = [tip], Geometry = geometry, MinFaceWeight = 0.01, YPlusP95 = 3, YPlusMax = 5 }, still).Failures,
            .. Gate(Good with { YPlusMin = 5, YPlusMax = 200, WallFunctionLayerPoints = 3 }, walls).Failures
        ];
        MeshGateFailure[] missing =
        [
            .. Gate(Good with { MinCellVolume = none, MaxNonOrthogonalityDeg = none, MaxInternalSkewness = none, MaxBoundarySkewness = none, MinStructuredDeterminant = null, MeanStructuredDeterminant = null,
                UpstreamChords = none, DownstreamChords = none, LayerExpansionRatio = none, LayerCoverage20PlusFraction = none, LayerCoverage10PlusFraction = none, RegionCoverage = [], Geometry = null,
                MinFaceWeight = none, YPlusP95 = null, YPlusMax = null }, still).Failures,
            .. Gate(Good with { RegionCoverage = [tip with { Faces = 0 }, tip with { Region = "root", FractionAtLeast10 = none }], Geometry = geometry with { AreaDeviationFraction = none, MaxAxisDeviationMeters = none } }).Failures,
            .. Gate(Good with { YPlusMin = null, YPlusMax = null, WallFunctionLayerPoints = null }, walls with { WallFunctionFeasible = true }).Failures
        ];
        // Every name that the gate can give is among them: they are read from its source, so a new one without words is red here.
        string source = File.ReadAllText(Path.Combine(PlacementTests.RepoRoot(), "src", "CfdWorkbench.Core", "CfdRun", "MeshGateEvaluator.cs"));
        string[] named = [.. System.Text.RegularExpressions.Regex.Matches(source, "Fail\\(\"(\\w+)\"").Select(m => m.Groups[1].Value).Distinct()];
        Assert.True(named.Length >= 24, $"read {named.Length} names");
        Assert.Empty(named.Except(bad.Concat(missing).Select(f => f.Measure)));
        var gate = Gate(Good) with { FailedCheckNames = ["Error in face tets", "Concave cells (using face planes)"] };
        foreach (var f in bad.Concat(missing)) Assert.False(string.IsNullOrWhiteSpace(MeshCardCopy.Reason(f, gate)), f.Measure + " has no words");
        foreach (var f in missing)
        {
            string words = MeshCardCopy.Reason(f, gate)!;
            Assert.Contains(f.Measure is "RegionCoverage" or "WingGeometry" || f.Measure.EndsWith(":Faces", StringComparison.Ordinal) || f.Measure.StartsWith("Layer", StringComparison.Ordinal) || f.Measure.StartsWith("Region", StringComparison.Ordinal) || f.Measure.StartsWith("Wing", StringComparison.Ordinal) || f.Measure == "WallFunctionLayerPoints" ? " not " : "was not measured", words, StringComparison.Ordinal);
            Assert.DoesNotContain("-1", words, StringComparison.Ordinal);
        }
        Assert.Equal("1 of OpenFOAM's mesh checks failed: Error in face tets", MeshCardCopy.Reason(bad.Single(f => f.Measure == "FailedCheckMeshCount"), gate));
        Assert.Equal("The cells lean too much: 75 degrees, limit 70", MeshCardCopy.Reason(bad.Single(f => f.Measure == "MaxNonOrthogonalityDeg"), gate));
        Assert.Null(MeshCardCopy.Reason(new MeshGateFailure("NewMeasure", 1, 2, "x"), gate));
        // An old row: a 0 that stood for nothing is no value.
        Assert.Equal("The flatness of the cells was not measured", MeshCardCopy.Reason(new MeshGateFailure("MinStructuredDeterminant", 0, 0.15, "x"), gate));
    }

    [Fact]
    public void ARefusedMesh_NeverOffersASolve_AndEachClassHasOneStep()
    {
        var gate = Gate(Good with { MaxNonOrthogonalityDeg = 70.69 });
        gate = gate with { Failures = [gate.Failures[0] with { Place = new(0, 0.465, 0, "foil", "water beyond the tip", "mesh in memory", 0.02313, 0) }] };
        foreach (var (named, foil) in One)
        {
            var run = Run("MESH-GATE-FAIL", foil, gate, shape: Off(0.957e-3));
            Assert.Equal(named, run.FoilClass!.Class);
            var card = Card(run);
            Assert.Equal(["What ran", "What happened", "Best next step", "Change to the foil", "Not proven"], card.Parts.Select(p => p.Title));
            Assert.All(card.Parts, p => Assert.False(string.IsNullOrWhiteSpace(p.Text)));
            Assert.Null(card.AlsoPossible);
            Assert.DoesNotContain("olve with", string.Join(" ", card.Parts.Select(p => p.Text)), StringComparison.Ordinal);
            Assert.StartsWith("The mesh was refused. The cells lean too much: 70.7 degrees, limit 70. In the water 23.1 mm beyond the tip, straight out from its nose. The meshed wing is 1.0 mm from the drawing, at the trailing edge.", card.WhatHappened, StringComparison.Ordinal);
            bool change = named is FoilClassRule.FrontCorner or FoilClassRule.RoundedCap or FoilClassRule.SteepWinglet or FoilClassRule.ThinSection or FoilClassRule.ThickSection;
            Assert.Equal(change, card.BestNextStep.Contains("choose Run", StringComparison.Ordinal));
            Assert.Equal(!change, card.BestNextStep.Contains("choose 2D section (root station)", StringComparison.Ordinal));
        }
    }

    [Fact]
    public void TheTipQuestion_SaysNothingOfTheChecks_AndKeepsThePersonsChoice()
    {
        foreach (var (_, foil) in One)
        {
            var card = Card(Run(WingShapeRule.RefusalCode, foil, shape: Off(6.4e-3)));
            Assert.Equal("Stopped before the mesh checks. The mesh would be 6.4 mm from the drawing, at the trailing edge. No mesh was made.", card.WhatHappened);
            Assert.StartsWith("Solve with a squared tip, 6.4 mm from your design.", card.AlsoPossible, StringComparison.Ordinal);
            Assert.DoesNotContain("olve", card.BestNextStep, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void EveryCodeOfTheMeshStep_HasItsCard_AndAMissingCheckIsNotJudged()
    {
        foreach (string code in new[] { "CFD-MESH-OPEN", "CFD-MESH-DICT", "CFD-MESH-PATCHES", "CFD-MESH-DETERMINANT", "CFD-MESH-FAILED" })
        {
            var card = Card(Run(code, Plain, reason: "The reason."));
            Assert.Equal("The mesh step failed in the app. The reason.", card.WhatHappened);
            Assert.Contains("not in the foil", card.BestNextStep, StringComparison.Ordinal);
        }
        Assert.Equal("No mesh was made. The reason.", Card(Run("CFD-MESH-TIP", Plain, reason: "The reason.")).WhatHappened);
        var unread = Card(Run("MESH-GATE-FAIL", Plain, Gate(Good with { MaxNonOrthogonalityDeg = double.NaN })));
        Assert.Equal("The mesh could not be judged. The lean of the cells was not measured.", unread.WhatHappened);
        Assert.Contains("Open Solver setup", unread.BestNextStep, StringComparison.Ordinal);
        Assert.StartsWith("The mesh could not be judged.", Card(Run("MESH-GATE-FAIL", Plain)).WhatHappened, StringComparison.Ordinal);
        // The first cell is too tall for the speed: the speed is what changes it, whatever the class.
        var fast = Gate(Good with { YPlusP95 = 1.4, YPlusMax = 2.5 }, Structured with { FieldIsStationary = true });
        Assert.Contains("Lower the speed", Card(Run("MESH-GATE-FAIL", Plain with { RoundedCap = true }, fast)).BestNextStep, StringComparison.Ordinal);
        // The same gate after the solve: the run stays Completed, as the pipeline leaves it, and its card says which of the two checks failed.
        foreach (var shape in new[] { null, Off(0.7e-3) })
        {
            var after = Run(null, Plain, fast, new(new(5, 9), new(5, 9)), shape);
            Assert.Equal(CfdRunState.Completed, after.CurrentState);
            Assert.StartsWith("The mesh passed its checks before the solve. After the solve the distance of the first cell from the wall failed its check. The first cell is too tall for this speed: y+ 1.4, limit 1. Place not recorded.", Card(after).WhatHappened, StringComparison.Ordinal);
            Assert.Equal(MeshCards.FirstCellTooTall, Card(after).BestNextStep);
            Assert.Equal([MeshCardCopy.WallFailedAfter], MeshCardCopy.Notes(after));
        }
        // A wing that gave no class is stopped with a card, and a shape that is no loft is offered nothing (Ruling 460).
        var unknown = Run(FoilClassRule.RefusalCode, Plain, reason: "One measure is not a number.") with { FoilClass = null };
        Assert.Equal("Stopped before a mesh was made. One measure is not a number.", MeshCards.Of(unknown, null, null)!.WhatHappened);
        var cloud = FoilClassRule.Of(Plain, Off(0.01));
        Assert.Equal(FoilClassRule.NotALoft, cloud.Class);
        foreach (string code in new[] { WingShapeRule.RefusalCode, "MESH-GATE-FAIL", CellLeanRule.HeldCode })
        {
            var none = MeshCards.Of(Run(code, Plain, Gate(Good with { MaxNonOrthogonalityDeg = 75 }), shape: Off(6.4e-3)), cloud, Off(6.4e-3))!;
            Assert.Equal(("Nothing is offered for a shape that is no set of sections.", null), (none.BestNextStep, none.AlsoPossible));
            Assert.Equal("The route for a shape that is no set of sections is not qualified: with the settings of the product snappyHexMesh grew no layers in one trial.", none.NotProven);
        }
        // A measured failure without a place says so, whatever the reason was.
        var placeless = MeshGateEvaluator.WithPlaces(Gate(Good with { MaxNonOrthogonalityDeg = 75 }), []);
        Assert.Equal("The mesh was refused. The cells lean too much: 75 degrees, limit 70. Place not recorded.", Card(Run("MESH-GATE-FAIL", Plain, placeless)).WhatHappened);
        // No card: a run that ended for another reason, a good run on its drawing, and a 2D section.
        foreach (var run in new[] { Run("CFD-CORES-SHORT", Plain), Run(null, Plain, shape: Off(1e-5)), Run("MESH-GATE-FAIL", Plain) with { Section = new("root", 0, 0.12, 0.5, 0, new string('0', 64)) } })
            Assert.Null(MeshCards.Of(run, run.FoilClass, run.ShapeDeviation));
        Assert.Equal("The mesh passed its checks. The meshed wing is 0.7 mm from the drawing, at the trailing edge.", Card(Run(null, Plain, shape: Off(0.7e-3))).WhatHappened);
        // A run saved before the class says so, and blames nothing.
        var old = Run("MESH-GATE-FAIL", Plain, Gate(Good with { MaxNonOrthogonalityDeg = 75 })) with { FoilClass = null, MeshChoice = null };
        Assert.Contains("Foil class not recorded.", MeshCards.Of(old, null, null)!.WhatRan, StringComparison.Ordinal);
        Assert.Contains("computed after the run", MeshCards.Of(old, FoilClassRule.Of(Plain), null, computedAfter: true)!.WhatRan, StringComparison.Ordinal);
    }

    /// <summary>Ruling 457 D5 and Ruling 458 D1: a winglet is held past either warning and where a lean is missing; at the warning it is not; a plain wing never is.</summary>
    [Fact]
    public void AWingletIsHeld_PastTheWarning_AndWhereItsLeanIsMissing()
    {
        var winglet = FoilClassRule.Of(Plain with { FrontAngleDeg = 45 });
        static CfdCellLean Lean(double? outer, double? corner) => new(new(outer, outer is null ? 0 : 9), new(corner, corner is null ? 0 : 9));
        foreach (var (lean, held) in new (CfdCellLean?, bool)[]
                 {
                     (Lean(35, 30), false), (Lean(35.01, 30), true), (Lean(35, 30.01), true), (Lean(null, 10), true), (Lean(10, null), true), (Lean(50, null), true), (null, true), (Lean(5, 5), false)
                 })
        {
            Assert.Equal(held, CellLeanRule.Holds(winglet, lean));
            Assert.Equal(held, CellLeanRule.Holds(null, lean));   // a wing without a class is not known to be no winglet
            Assert.Equal(held, CellLeanRule.Holds(FoilClassRule.Of(Plain with { FrontAngleDeg = 70 }), lean));
            Assert.Equal(held, CellLeanRule.Holds(FoilClassRule.Of(Plain with { FrontAngleDeg = 70, OutlineSlope = 2.5 }), lean));
            Assert.False(CellLeanRule.Holds(FoilClassRule.Of(Plain), lean));
        }
        var card = Card(Run(CellLeanRule.HeldCode, Plain with { FrontAngleDeg = 45 }, Gate(Good), Lean(46.9, 62.8)));
        Assert.Equal("Stopped before the solve. The mesh passed its checks. The cells lean by 47 degrees near the tip (warning 35) and by 63 degrees at the tip's front corner (warning 30). A run whose cells leaned by 58 degrees once stalled. No winglet has been solved yet.", card.WhatHappened);
        Assert.Equal(("Check one section instead: choose 2D section (root station).", null), (card.BestNextStep, card.AlsoPossible));
        Assert.Contains("The lean of the cells was not measured.", Card(Run(CellLeanRule.HeldCode, Plain with { FrontAngleDeg = 45 }, Gate(Good))).WhatHappened, StringComparison.Ordinal);

        // A plain wing that leans as far says so beside its result, and a run saved before the class says nothing of it.
        var plain = Run(null, Plain, Gate(Good), Lean(60.8, 33.9));
        Assert.Equal(["The cells lean by 61 degrees near the tip (warning 35) and by 34 degrees at the tip's front corner (warning 30). A run whose cells leaned by 58 degrees once stalled."], MeshCardCopy.Notes(plain));
        Assert.Equal(" · The cells lean by 61 degrees near the tip (warning 35) and by 34 degrees at the tip's front corner (warning 30). A run whose cells leaned by 58 degrees once stalled", MeshCardCopy.Clause(plain));
        Assert.Equal(["The lean of the cells was not measured."], MeshCardCopy.Notes(Run(null, Plain, Gate(Good))));
        Assert.Empty(MeshCardCopy.Notes(Run(null, Plain, Gate(Good), Lean(8.9, 13.3))));
        Assert.Empty(MeshCardCopy.Notes(plain with { FoilClass = null, MeshChoice = null }));
        Assert.Equal("", MeshCardCopy.Clause(plain with { FoilClass = null, MeshChoice = null }));
        var cap = Run(null, Plain with { RoundedCap = true }, Gate(Good), Lean(5, 5));
        Assert.Equal(["The app's wing mesher is not proven for this class: rounded cap."], MeshCardCopy.Notes(cap));
        Assert.Equal(" · The app's wing mesher is not proven for this class: rounded cap", MeshCardCopy.Clause(cap));
    }

    [Fact]
    public void AValueThatLooksLikeItsLimit_IsShownWithMorePlaces()
    {
        Assert.Equal("slope 0.55001, limit 0.55", MeshCardCopy.Filled("slope {0}, limit {1}", 0.55001, 0.55, 2));
        Assert.Equal("slope 2.48, limit 0.55", MeshCardCopy.Filled("slope {0}, limit {1}", 2.4803, 0.55, 2));
        Assert.Equal("70 70", MeshCardCopy.Filled("{0} {1}", 70, 70, 1));
        string tapered = MeshCardCopy.Class(FoilClassRule.Of(WingFamily.All().Single(w => w.Name == "recipe-Tapered").Source(), TestContext.Current.CancellationToken));
        Assert.Equal("Cornered tip (slope 2.48, limit 0.55; tip face 17 % of the chord, closing up to 5.4 %; tightest turn 1.7 mm, closing from 5.3 mm). Also: thin section (the tip is 2.13 mm thick, limit 5.28 mm for a tip this narrow).", tapered);
    }
}
