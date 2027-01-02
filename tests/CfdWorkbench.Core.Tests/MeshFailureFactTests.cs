using System.Globalization;
using System.Text;
using CfdWorkbench.Core;
using CfdWorkbench.Core.CfdRun;
using Xunit;

namespace CfdWorkbench.Core.Tests;

/// <summary>
/// The facts of a refused mesh and of a foil's class in the run record (FR-374, FR-375): measured or missing, the place on the foil, the lean with
/// the number of faces that it was read from. They are xunit tests of their own, as those of the wing family.
/// </summary>
public class MeshFailureFactTests
{
    private static readonly MeshGateOptions Structured = new(WallTreatmentKind.WallResolved, MeshKind.Structured, FieldIsStationary: false);
    private static MeshMetrics Good => CfdRunModelTests.GoodMetrics() with { MinStructuredDeterminant = 0.5, MeanStructuredDeterminant = 0.9 };

    /// <summary>A value that is missing and the same measure measured bad: the verdict is the same, and the row says which it was.</summary>
    [Fact]
    public void AFailureSays_WhetherItsNumberWasMeasured()
    {
        Assert.True(MeshGateEvaluator.EvaluateMeshGate(Good, Structured).Passed, "the case: a good mesh passes");
        var walls = new MeshGateOptions(WallTreatmentKind.WallFunction, MeshKind.UnstructuredOpenFoam, FieldIsStationary: true, WallFunctionFeasible: true);
        var wall = Good with { YPlusMin = 40, YPlusMax = 60, WallFunctionLayerPoints = 20 };
        Assert.True(MeshGateEvaluator.EvaluateMeshGate(wall, walls).Passed, "the case: a good wall-function mesh passes");
        foreach (var (measure, missing, bad, options) in new[]
                 {
                     ("MinStructuredDeterminant", Good with { MinStructuredDeterminant = null }, Good with { MinStructuredDeterminant = 0 }, Structured),
                     ("MeanStructuredDeterminant", Good with { MeanStructuredDeterminant = null }, Good with { MeanStructuredDeterminant = 0 }, Structured),
                     ("YPlusMin", wall with { YPlusMin = null }, wall with { YPlusMin = 0 }, walls),
                     ("WallFunctionLayerPoints", wall with { WallFunctionLayerPoints = null }, wall with { WallFunctionLayerPoints = 0 }, walls),
                     ("MaxNonOrthogonalityDeg", Good with { MaxNonOrthogonalityDeg = double.NaN }, Good with { MaxNonOrthogonalityDeg = 75 }, Structured),
                     ("MinFaceWeight", Good with { MinFaceWeight = double.NaN }, Good with { MinFaceWeight = 0.01 }, Structured),
                     ("MinCellVolume", Good with { MinCellVolume = double.NaN }, Good with { MinCellVolume = -1e-12 }, Structured)
                 })
        {
            MeshGateFailure One(MeshMetrics m) => Assert.Single(MeshGateEvaluator.EvaluateMeshGate(m, options).Failures, f => f.Measure == measure);
            Assert.Equal((MeshFailureState.Missing, -1.0, false), (One(missing).State, One(missing).Observed, MeshFailureState.WasMeasured(One(missing))));
            Assert.Equal((MeshFailureState.Measured, true), (One(bad).State, MeshFailureState.WasMeasured(One(bad))));
        }
        foreach (var (measure, missing) in new[]
                 {
                     ("RegionCoverage", Good with { RegionCoverage = [] }), ("WingGeometry", Good with { Geometry = null }),
                     ("Region:tip:Faces", Good with { RegionCoverage = [new RegionLayerCoverage("tip", 0, 0, 0, 0)] })
                 })
            Assert.Equal(MeshFailureState.Missing, Assert.Single(MeshGateEvaluator.EvaluateMeshGate(missing, Structured).Failures, f => f.Measure == measure).State);
    }

    /// <summary>A row saved before the field: -1 is missing, and a 0 of the four measures that were written so without a measurement is not known.</summary>
    [Fact]
    public void AnOldFailure_WithA0OfAMeasureThatWasNeverTaken_IsNotKnown()
    {
        static bool Measured(string measure, double observed) => MeshFailureState.WasMeasured(new MeshGateFailure(measure, observed, 1, "x"));
        foreach (string measure in new[] { "MinStructuredDeterminant", "MeanStructuredDeterminant", "YPlusMin", "WallFunctionLayerPoints" })
            Assert.Equal((false, false, true), (Measured(measure, 0), Measured(measure, -1), Measured(measure, 0.1)));
        Assert.Equal((true, false, false, false), (Measured("MinCellVolume", 0), Measured("MaxNonOrthogonalityDeg", -1), Measured("RegionCoverage", 0), Measured("Region:tip:Faces", 0)));
    }

    [Fact]
    public void ALeanReadFromNoFace_IsNoNumber()
    {
        var mesh = StructuredWingMeshTests.TwoCells(collapsed: false);
        var q = StructuredMeshQuality.Measure(mesh, TestContext.Current.CancellationToken);
        Assert.Equal((0.0, 0.0), (q.OuterTipTilt, q.CornerTilt));
        Assert.Equal(new CfdCellLean(new(null, 0), new(null, 0)), q.Lean);
    }

    /// <summary>A gate that read nothing seals: no number of it is NaN, and each missing measure has its failure.</summary>
    [Fact]
    public void AGateThatReadNothing_IsStored_WithoutANumberThatIsNone()
    {
        double none = double.NaN;
        var gate = MeshGateEvaluator.EvaluateMeshGate(Good with
        {
            MinCellVolume = none, MaxNonOrthogonalityDeg = none, MaxInternalSkewness = none, MaxBoundarySkewness = none, MinFaceWeight = none, LayerCoverage20PlusFraction = none, LayerCoverage10PlusFraction = none,
            RegionCoverage = [new RegionLayerCoverage("tip", 0, none, none, 5)], Geometry = new WingGeometryDeviation(none, 1, none, none), YPlusP95 = none, YPlusMax = double.PositiveInfinity
        }, Structured with { FieldIsStationary = true });
        Assert.Null(Store(r => r with { MeshGate = gate }, out byte[] kept));
        var read = new AuthoringSession();
        read.Reopen(kept);
        var back = Assert.Single(read.ReadCfdLedger().Runs).Run.MeshGate!;
        Assert.Equal((null, null, null, null, null, null), (back.MinCellVolume, back.MaxNonOrthogonalityDeg, back.MaxInternalSkewness, back.MaxBoundarySkewness, back.YPlusP95, back.YPlusMax));
        foreach (string measure in new[] { "MinCellVolume", "MaxNonOrthogonalityDeg", "MaxInternalSkewness", "MaxBoundarySkewness", "Region:tip:FractionAtLeast10", "WingAreaDeviationFraction", "YPlusP95", "YPlusMax" })
            Assert.Equal(MeshFailureState.Missing, Assert.Single(back.Failures, f => f.Measure == measure).State);
    }

    /// <summary>The place of Tapered's steepest cell against docs/proof/wing-family/table.tsv: 23.13 mm beyond the tip, straight out from its nose.</summary>
    [Fact]
    public void ThePlaceOfAFailure_IsTheOneOfTheFamilysTable()
    {
        var stop = TestContext.Current.CancellationToken;
        string[][] table = [.. File.ReadAllText(Path.Combine(PlacementTests.RepoRoot(), "docs", "proof", "wing-family", "table.tsv")).ReplaceLineEndings("\n").Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(l => l.Split('\t'))];
        string[] row = table.Single(l => l[1] == "recipe-Tapered" && l[2] == "1.40");
        string Cell(string column) => row[Array.IndexOf(table[0], column)];
        byte[] source = WingFamily.All().Single(w => w.Name == "recipe-Tapered").Source();
        var q = StructuredMeshQuality.Measure(StructuredWingMesh.Build(source, 1.4e-6, new DomainExtents(), cancellation: stop), stop);
        var places = q.Places(source);
        var gate = MeshGateEvaluator.WithPlaces(MeshGateEvaluator.EvaluateMeshGate(Good with { MaxNonOrthogonalityDeg = q.MaxNonOrthogonality, UpstreamChords = 1 }, Structured), places);
        var lean = Assert.Single(gate.Failures, f => f.Measure == "MaxNonOrthogonalityDeg");
        double beyond = double.Parse(Cell("nonorth_at").Split(' ')[2], CultureInfo.InvariantCulture);
        Assert.Equal(("water beyond the tip", "foil", "mesh in memory"), (lean.Place?.Part, lean.Place?.Frame, lean.Place?.Source));
        Assert.Equal(beyond, lean.Place!.AwayMeters * 1000, 1);
        Assert.InRange(lean.Place.ChordFraction, 0, 0.05);
        Assert.Equal(double.Parse(Cell("tilt_outer_deg"), CultureInfo.InvariantCulture), q.Lean.Outer.Degrees!.Value, 1);
        Assert.Equal(double.Parse(Cell("tilt_corner_deg"), CultureInfo.InvariantCulture), q.Lean.Corner.Degrees!.Value, 1);
        Assert.True(q.Lean.Outer.Faces > 100 && q.Lean.Corner.Faces > 100, $"faces looked at: {q.Lean.Outer.Faces} and {q.Lean.Corner.Faces}");
        // The measure holds a few sections at a time and not the mesh: far under the goal of 17 bytes for each cell (200 MB at 12 million).
        Assert.Equal(0, q.TripleVolumes.Length + q.FaceCentres.Length + q.CellCentres.Length);
        Assert.InRange(q.WorkingBytes, 1, 200_000_000);
        // What is not in memory says so, and a value that is not the gate's gives no place.
        Assert.Equal((null, "no place is taken of this measure"), (gate.Failures.Single(f => f.Measure == "UpstreamChords").Place, gate.Failures.Single(f => f.Measure == "UpstreamChords").PlaceUnavailable));
        var other = MeshGateEvaluator.WithPlaces(MeshGateEvaluator.EvaluateMeshGate(Good with { MaxNonOrthogonalityDeg = 80, MinFaceWeight = double.NaN }, Structured), places);
        Assert.All(other.Failures, f => Assert.Null(f.Place));
        Assert.Equal("not measured", other.Failures.Single(f => f.Measure == "MinFaceWeight").PlaceUnavailable);
    }

    [Fact]
    public void APlaceOnTheWall_IsCalledByItsPart()
    {
        byte[] source = WingFamily.Draw(new());
        var s = Placement.PlacedSections(source, [0.5, 0.999], [0.0, 0.5, 1.0], TestContext.Current.CancellationToken);
        string Part(Point3 p, double dx = 0, double dz = 0, double? y = null) => StructuredMeshQuality.PlaceOf(source, 0.45, p.X + dx, y ?? p.Y, p.Z + dz).Part;
        Assert.Equal(["nose", "surface", "trailing edge", "tip", "water behind", "water round the wing", "water round the wing", "water beyond the tip"],
            [Part(s[0].Upper[0]), Part(s[0].Upper[1]), Part(s[0].Upper[2]), Part(s[1].Upper[1]), Part(s[0].Upper[2], dx: 0.1), Part(s[0].Upper[1], dz: 0.1), Part(s[0].Upper[0], dx: -0.1), Part(s[1].Upper[1], y: 0.46)]);
    }

    private static string? Store(Func<CfdRunRecord, CfdRunRecord> change, out byte[] image)
    {
        var session = new AuthoringSession();
        session.Open(FoilSource.NewDefault(), Guid.NewGuid().ToString("D"), true);
        image = [];
        try
        {
            session.RecordCfdRun(CfdRunRecords.Seal(change(CfdRunEnvelopeTests.MakeCompletedCfdRun(session))));
            image = session.SaveImage();
            return null;
        }
        catch (ContractError e) { return e.Code; }
        catch (ArgumentException) { return "NOT-A-NUMBER"; }   // the record cannot even be written
    }

    /// <summary>The new facts are kept and read back, a run without them is written as before, and a row that contradicts itself is refused.</summary>
    [Fact]
    public void TheRecord_KeepsTheClass_AndARunWithoutOneIsAsBefore()
    {
        var foil = FoilClassRule.Of(WingFamily.Draw(new() { Winglet = 45, Droop = 0 }), TestContext.Current.CancellationToken);
        Assert.Equal(FoilClassRule.Winglet, foil.Class);
        var choice = new CfdMeshChoice(WingShapeDeviation.StructuredMesher, CfdMeshChoice.ByClass, true, 1.4e-6);
        var lean = new CfdCellLean(new(47.4, 900), new(null, 0));
        Assert.Null(Store(r => r with { FoilClass = foil, MeshChoice = choice, CellLean = lean }, out byte[] kept));
        var read = new AuthoringSession();
        read.Reopen(kept);
        var run = Assert.Single(read.ReadCfdLedger().Runs);
        Assert.Equal(CfdRecordIntegrity.Intact, run.Integrity);
        Assert.Equal((foil.Class, foil.RuleVersion, choice, lean), (run.Run.FoilClass!.Class, run.Run.FoilClass.RuleVersion, run.Run.MeshChoice, run.Run.CellLean));
        Assert.Equal(foil.Measures, run.Run.FoilClass.Measures);

        Assert.Null(Store(r => r, out byte[] plain));
        string text = Encoding.UTF8.GetString(plain);
        foreach (string added in new[] { "foilClass", "meshChoice", "cellLean", "placeUnavailable", "\"place\"" }) Assert.DoesNotContain(added, text, StringComparison.Ordinal);

        foreach (var (what, bad) in new (string, Func<CfdRunRecord, CfdRunRecord>)[]
                 {
                     ("a class of no name", r => r with { FoilClass = foil with { Class = "flat" } }),
                     ("its own class beside it", r => r with { FoilClass = foil with { Also = [foil.Class] } }),
                     ("a measure that is no number", r => r with { FoilClass = foil with { Measures = [new("outline-slope", double.NaN, "1", null)] } }),
                     ("no rule version", r => r with { FoilClass = foil with { RuleVersion = 0 } }),
                     ("nobody chose", r => r with { FoilClass = foil, MeshChoice = choice with { ChosenBy = "app" } }),
                     ("proven for no class", r => r with { MeshChoice = choice }),
                     ("a lean read from no face", r => r with { CellLean = new(new(0, 0), new(1, 5)) })
                 })
            Assert.True(Store(bad, out _) is "DOC-SCHEMA" or "NOT-A-NUMBER", what + " was stored");
    }
}
