using System.Globalization;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using CfdWorkbench.Core.CfdRun;
using Xunit;

namespace CfdWorkbench.Core.Tests;

/// <summary>
/// The closing-tip mesher (FR-376, docs/design/closing-tip-mesher-slices.md, slice 1): it makes the mesh that was solved first, file for file, and it
/// refuses a tip on which its cells fold. They are xunit tests of their own, so that no registration list changes.
/// </summary>
public class ClosingTipMeshTests
{
    /// <summary>The input of the first solve and its five mesh files, from docs/proof/closing-tip-mesh/first-solve/sha256.txt.</summary>
    private const string SolvedInput = "6ee42e64d65ba847739e04ae36beb9ff44afed9d36d99118743801d83e8b16c9";
    private const double SolvedCellMeters = 1.4e-6, SolvedAngle = 3;

    /// <summary>Nodes whose coordinates are summed into one line of the reference, and how far a sum may be off on another processor (m).</summary>
    private const int Block = 16_384;
    private const double SumTolerance = 1e-8;

    private static readonly DomainExtents SolvedDomain = new(12, 24, 6, 12.25);

    private static string Reference => Path.Combine(PlacementTests.RepoRoot(), "tests", "CfdWorkbench.Core.Tests", "Fixtures", "closing-tip-solved-sums.tsv");

    private static string[] Lines(string path) => File.ReadAllText(path).ReplaceLineEndings("\n").Split('\n', StringSplitOptions.RemoveEmptyEntries);

    private static byte[] Wing(string name) => File.ReadAllBytes(Path.Combine(PlacementTests.RepoRoot(), "tests", "CfdWorkbench.Core.Tests", "WingFamily", name + ".foil"));

    private static StructuredWingMeshData Build(byte[] source, CancellationToken cancellation) =>
        ClosingTipMesh.Build(source, SolvedCellMeters, SolvedDomain, SolvedAngle, cancellation);

    /// <summary>A case on this mesher at an angle, as the solved one was but for it.</summary>
    private static TypedCaseModel Case(double angle, MeshGenerator mesher = MeshGenerator.ClosingTip)
    {
        var sample = CfdRunModelTests.SampleCase();
        return sample with { Op = sample.Op with { AlphaDeg = angle }, Domain = SolvedDomain, Mesh = new MeshSettings(FirstLayerHeightMeters: SolvedCellMeters, Mesher: mesher) };
    }

    /// <summary>
    /// The solved wing and the one in the family differ in the name of the foil alone: with that name written in, the file is the solved one to the
    /// byte. Connectivity has to be the solved one everywhere. The coordinates are it to the last digit on ARM64, where the mesh was made; elsewhere
    /// the last digits may differ, and the plain and the weighted sums of each block of nodes are held. It is made as a run makes it, from the
    /// dictionary of its case: first cell, domain and the angle of its wake all come through there.
    /// </summary>
    [Fact]
    public void ClosingTip_IsTheMeshThatWasSolved()
    {
        byte[] source = Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(Wing("closing-sheared-ellipse")).Replace("foil \"Sheared ellipse\"", "foil \"SweptInflectedSurf spike\"", StringComparison.Ordinal));
        Assert.Equal(SolvedInput, Convert.ToHexStringLower(SHA256.HashData(source)));

        var (mesher, mesh) = StructuredCase.BuildMesh(StructuredCase.BuildDict(Case(SolvedAngle)), source, TestContext.Current.CancellationToken);

        Assert.Equal(MeshGenerator.ClosingTip, mesher);
        Assert.Equal((6_692_612, 6_822_816, 20_207_734), (mesh.Cells, mesh.Points, mesh.Faces));
        var solved = Lines(Path.Combine(PlacementTests.RepoRoot(), "docs", "proof", "closing-tip-mesh", "first-solve", "sha256.txt"))
            .Select(l => l.Split("  ")).Where(l => l[1].StartsWith("constant/polyMesh/", StringComparison.Ordinal)).ToDictionary(l => l[1].Split('/')[^1], l => l[0]);
        var made = Hashes(mesh);
        Assert.Equal(["boundary", "faces", "neighbour", "owner", "points"], solved.Keys.Order(StringComparer.Ordinal));
        foreach (string file in new[] { "faces", "owner", "neighbour", "boundary" }) Assert.True(solved[file] == made[file], $"{file} is not that of the solved mesh");
        Assert.Equal("", WorstSum(Sums(mesh), SumTolerance));
        // The reference allows both on another processor; the log says which it was.
        Console.WriteLine($"CLOSING-TIP {RuntimeInformation.ProcessArchitecture}: points {(solved["points"] == made["points"] ? "equal to the solved file by hash" : "differ from the solved file in the last digits")}");
        if (RuntimeInformation.ProcessArchitecture == Architecture.Arm64) Assert.True(solved["points"] == made["points"], "points is not that of the solved mesh");

        // The two instruments see a node that is moved by 0.01 mm, a neighbour moved against it, and two cells exchanged.
        mesh.Z[4_000_000] += 1e-5;
        Assert.Contains("block 244", WorstSum(Sums(mesh), SumTolerance), StringComparison.Ordinal);
        mesh.Z[4_000_001] -= 1e-5;
        Assert.Contains("block 244", WorstSum(Sums(mesh), SumTolerance), StringComparison.Ordinal);
        mesh.Z[4_000_000] = double.NaN;
        Assert.Contains("block 244", WorstSum(Sums(mesh), SumTolerance), StringComparison.Ordinal);
        (mesh.Owner[0], mesh.Owner[^1]) = (mesh.Owner[^1], mesh.Owner[0]);
        Assert.NotEqual(solved["owner"], Hashes(mesh)["owner"]);
    }

    /// <summary>Bell's tip turns in 2 mm: above its front corner the cells fold, and no mesh of it may leave the mesher. Tapered folds on the wall already. Swept
    /// comes out whole and is refused on a line of the proof program: 60 of its faces have a bad tetrahedral split.</summary>
    [Theory]
    [InlineData("recipe-Bell", "cells are folded, the nearest")]
    [InlineData("recipe-Tapered", "cells of its surface mesh fold")]
    [InlineData("recipe-SweptInflectedSurf", "60 faces of its cells split into folded tetrahedra, the first at x ")]
    public void ClosingTip_ATipOnWhichItsCellsFold_IsRefused(string wing, string why)
    {
        var refusal = Assert.Throws<ContractError>(() => Build(Wing(wing), TestContext.Current.CancellationToken));
        Assert.Equal("CFD-MESH-TIP", refusal.Code);
        Assert.Contains(why, refusal.Message, StringComparison.Ordinal);
    }

    /// <summary>A cell with two layers exchanged, one turned inside out and one with a coordinate that is no number are all refused; a whole cell is not.</summary>
    [Fact]
    public void ClosingTip_AFoldedCell_OrOneWithoutANumber_IsNoMesh()
    {
        static MeshVector[] Cube() => [new(0, 0, 0), new(1, 0, 0), new(1, 1, 0), new(0, 1, 0), new(0, 0, 1), new(1, 0, 1), new(1, 1, 1), new(0, 1, 1)];
        static void Inspect(MeshVector[] points, int[] cell) => ClosingTipMesh.RequireNoInvertedCell(points, cell, 10, new ClosingTipWork(TestContext.Current.CancellationToken));
        int[] whole = [0, 1, 2, 3, 4, 5, 6, 7];
        Inspect(Cube(), whole);
        Assert.Equal("CFD-MESH-TIP", Assert.Throws<ContractError>(() => Inspect(Cube(), [4, 5, 6, 7, 0, 1, 2, 3])).Code);
        foreach (MeshVector corner in new MeshVector[] { new(0.3, 0.3, -0.2), new(1, 1, double.NaN), new(double.PositiveInfinity, 1, 1), new(1, 1, 0) })
        {
            var points = Cube();
            points[6] = corner;
            Assert.Equal("CFD-MESH-TIP", Assert.Throws<ContractError>(() => Inspect(points, whole)).Code);
        }
    }

    [Fact]
    public void ClosingTip_RefusesWhatIsNoSizeAndNoOpenTip()
    {
        byte[] ellipse = Wing("closing-sheared-ellipse");
        var none = CancellationToken.None;
        foreach (double size in new[] { 0, -1e-6, double.NaN, double.PositiveInfinity })
        {
            Assert.Equal("CFD-CASE-NONFINITE", Assert.Throws<ContractError>(() => ClosingTipMesh.Build(ellipse, size, SolvedDomain, SolvedAngle, none)).Code);
            Assert.Equal("CFD-CASE-NONFINITE", Assert.Throws<ContractError>(() => ClosingTipMesh.Build(ellipse, SolvedCellMeters, SolvedDomain with { LateralHalfSpans = size }, SolvedAngle, none)).Code);
        }
        Assert.Equal("CFD-CASE-NONFINITE", Assert.Throws<ContractError>(() => ClosingTipMesh.Build(ellipse, SolvedCellMeters, SolvedDomain, double.NaN, none)).Code);
        Assert.Equal("CFD-MESH-TIP", Assert.Throws<ContractError>(() => Build(FoilSource.PatchTipCap(ellipse, "rounded"), none)).Code);
    }

    /// <summary>The line of 65 degrees by itself: two whole cells whose centres lie 64.9 degrees off the normal of their face pass, at 65.1 they do not.</summary>
    [Fact]
    public void ClosingTip_ALeanOver65Degrees_IsNoMesh()
    {
        static void Inspect(double degrees)
        {
            // Two skew boxes on one square face, each of them a stack that leans by the angle.
            double shift = Math.Tan(degrees * Math.PI / 180);
            MeshVector[] points = [.. Enumerable.Range(0, 3).SelectMany(l => new MeshVector[] { new(l * shift, 0, l), new(1 + l * shift, 0, l), new(1 + l * shift, 1, l), new(l * shift, 1, l) })];
            ClosingTipFaces.Require(points, [0, 1, 2, 3, 4, 5, 6, 7, 4, 5, 6, 7, 8, 9, 10, 11], [-1, 1, -1, -1, -1, -1, 0, -1, -1, -1, -1, -1], new ClosingTipWork(TestContext.Current.CancellationToken));
        }
        Inspect(64.9);
        var refusal = Assert.Throws<ContractError>(() => Inspect(65.1));
        Assert.Equal("CFD-MESH-TIP", refusal.Code);
        Assert.Contains("the most by 65.1 degrees at x 2.7, y 0.5, z 1.0 mm", refusal.Message, StringComparison.Ordinal);
    }

    /// <summary>A first cell so thin that its counts run over an integer is refused before anything is made, and so is one thicker than the layers.</summary>
    [Theory]
    [InlineData(double.Epsilon, "CFD-FIRST-CELL-INVALID")]
    [InlineData(1e-13, "CFD-FIRST-CELL-INVALID")]
    [InlineData(1e-10, "CFD-FIRST-CELL-INVALID")]
    [InlineData(1e3, "CFD-MESH-TIP")]
    [InlineData(1e306, "CFD-MESH-TIP")]
    public void ClosingTip_AFirstCellThatGivesNoCount_IsRefused(double height, string code)
    {
        var refusal = Assert.Throws<ContractError>(() => ClosingTipMesh.Build(Wing("closing-sheared-ellipse"), height, SolvedDomain, SolvedAngle, TestContext.Current.CancellationToken));
        Assert.Equal(code, refusal.Code);
        Assert.Contains("first cell", refusal.Message, StringComparison.Ordinal);
    }

    /// <summary>Of the drawing this mesher reads what <see cref="Placement.PlacedSections"/> gives, to the last bit: its own angles place no point of it.</summary>
    [Fact]
    public void ClosingTip_ReadsTheDrawing_AsItIsPlaced()
    {
        byte[] source = Wing("closing-sheared-ellipse-gull5");
        var wing = new ClosingTipWing(source, TestContext.Current.CancellationToken);
        foreach (int station in new[] { 0, 1, 700, 1500, 2999, 3000 })
        {
            var placed = Placement.PlacedSections(source, [ClosingTipWing.StationAt(station)], [.. Enumerable.Range(0, 501).Select(ClosingTipWing.ChordAt)], TestContext.Current.CancellationToken)[0];
            for (int j = 0; j <= 500; j++)
            {
                var (upperX, upperZ, lowerX, lowerZ) = wing.Sample(station, j);
                double[] read = [upperX, upperZ, lowerX, lowerZ], drawn = [placed.Upper[j].X * 1e3, placed.Upper[j].Z * 1e3, placed.Lower[j].X * 1e3, placed.Lower[j].Z * 1e3];
                Assert.Equal(drawn.Select(BitConverter.DoubleToInt64Bits), read.Select(BitConverter.DoubleToInt64Bits));
            }
        }
    }

    /// <summary>
    /// Nobody reaches this mesher before its last slice, also not as an experiment: the one switch is off, its mesh is made in the one place that reads
    /// a case's dictionary, and only the files below it know the mesher. No entry does: no window, no command, no plan of Studio, no retry.
    /// </summary>
    [Fact]
    public void ClosingTip_IsOffered_ToNobody()
    {
        Assert.False(ClosingTipMesh.Offered);
        string source = Path.Combine(PlacementTests.RepoRoot(), "src");
        string[] files = [.. Directory.EnumerateFiles(source, "*.cs", SearchOption.AllDirectories).Where(f => !f.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar, StringComparison.Ordinal))];
        Assert.Contains(files, f => Path.GetFileName(f) == "ClosingTipMesh.cs");
        string[] With(params string[] words) => [.. files.Where(f => File.ReadAllText(f) is var text && words.Any(w => text.Contains(w, StringComparison.Ordinal))).Select(f => Path.GetFileName(f)).Order(StringComparer.Ordinal)];
        Assert.Equal(["StructuredCase.cs"], With("ClosingTipMesh.Build(", "ClosingTipMesh.Make("));
        Assert.Equal(["CfdCaseModels.cs", "CfdCasePipelineService.cs", "StructuredCase.cs", "TypedCaseModel.cs"], With("MeshGenerator.ClosingTip"));
        Assert.Equal(["CfdCasePipelineService.cs", "WingShapeDeviation.ClosingTip.cs"], With("MeasureClosingTip("));
        // One way leads from a folder to a mesh, and it takes the dictionary of the staged case, not the folder's (Pipeline_TheFilesForTheMesh_AreTheStagedOnes_OrThereIsNoMesh).
        Assert.Equal(["ICfdRunSubstrate.cs"], With("StructuredCase.BuildMesh("));
        Assert.Equal(["StructuredCase.cs"], With("WakeAngleOf("));
    }

    /// <summary>
    /// The product's own meshers are told apart from the others in one place. The pipeline and the emitter ask there, and not for one mesher by name;
    /// what is left by name says who chose the mesher.
    /// </summary>
    [Fact]
    public void ClosingTip_IsOneOfTheProductsOwnMeshers_ByOneTest()
    {
        Assert.Equal([MeshGenerator.Structured, MeshGenerator.ClosingTip], Enum.GetValues<MeshGenerator>().Where(StructuredCase.Meshes));
        string source = Path.Combine(PlacementTests.RepoRoot(), "src");
        foreach (string file in new[] { "CfdWorkbench.Core/CfdRun/OpenFoamCaseEmitter.cs", "CfdWorkbench.Analysis/CfdRun/CfdCasePipelineService.cs", "CfdWorkbench.Analysis/CfdRun/CfdCaseModels.cs" })
            Assert.DoesNotContain("== MeshGenerator.Structured", File.ReadAllText(Path.Combine(source, file)), StringComparison.Ordinal);
    }

    /// <summary>
    /// The wake of a mesh lies at the angle that its dictionary names, down as well as up. Against the mesh at no angle: only heights differ, nothing ahead of
    /// the wing's last point moves, and at the outlet the wake has come down by the tangent of the angle over the way from there, but for the length over which it turns.
    /// </summary>
    [Fact]
    public void ClosingTip_ItsWakeLiesAtTheSignedAngleOfItsDictionary()
    {
        byte[] source = Wing("closing-sheared-ellipse");
        StructuredWingMeshData At(double angle) => StructuredCase.BuildMesh(StructuredCase.BuildDict(Case(angle)), source, TestContext.Current.CancellationToken).Mesh;
        var (level, down) = (At(0), At(-4));
        Assert.True(level.X.AsSpan().SequenceEqual(down.X) && level.Y.AsSpan().SequenceEqual(down.Y), "a node moved along or across");
        var wall = level.Patches.Single(p => p.Name == "wing");
        int from = level.FaceStart[wall.Start], to = level.FaceStart[wall.Start + wall.Count];
        double last = level.FaceNodes.Skip(from).Take(to - from).Max(n => level.X[n]), outlet = level.X.Max(), most = 0, least = 0;
        for (int k = 0; k < level.X.Length; k++)
        {
            double rise = down.Z[k] - level.Z[k];
            if (rise != 0 && level.X[k] <= last) Assert.Fail($"node {k} ahead of the wing's end moved by {rise} m");
            (most, least) = (Math.Max(most, rise), Math.Min(least, rise));
        }
        Assert.Equal(0, most);
        Assert.InRange(least / (Math.Tan(-4 * Math.PI / 180) * (outlet - last)), 0.85, 1.0);
    }

    /// <summary>
    /// The angle of the wake goes through the dictionary with any sign and to the last digit, and into the mesh hash of this mesher alone. Today's
    /// mesher says nothing of itself there, so that its dictionary is the one of every run before. A dictionary that names another mesher, or none of an angle, is no case.
    /// </summary>
    [Fact]
    public void ClosingTip_TheAngleOfItsWake_IsInTheDictionaryAndInTheMeshHash()
    {
        double[] angles = [-2, 0, 3, 3 + 1e-14, -4.123456789012345];
        foreach (double angle in angles)
        {
            string text = StructuredCase.BuildDict(Case(angle));
            Assert.Equal(angle, StructuredCase.WakeAngleOf(text));
            Assert.Equal((SolvedCellMeters, SolvedDomain), StructuredCase.ParseDict(text) is var read ? (read.FirstLayerHeightMeters, read.Domain) : default);
            Assert.Equal(angle, StructuredCase.WakeAngleOf(OpenFoamCaseEmitter.EmitCaseFiles(Case(angle))[StructuredCase.DictPath]));
            string today = StructuredCase.BuildDict(Case(angle, MeshGenerator.Structured));
            Assert.Null(StructuredCase.WakeAngleOf(today));
            Assert.DoesNotContain("wake", today, StringComparison.Ordinal);
        }
        Assert.Equal(angles.Length, angles.Select(a => Case(a).ComputeMeshHash()).Distinct().Count());
        Assert.Single(angles.Select(a => Case(a, MeshGenerator.Structured).ComputeMeshHash()).Distinct());
        Assert.Equal(Case(3).ComputeMeshHash(), Case(3).ComputeMeshHash());

        string whole = StructuredCase.BuildDict(Case(3));
        foreach (string spoiled in new[]
        {
            whole.Replace("wakeAngleDegrees 3;", "", StringComparison.Ordinal), whole.Replace("wakeAngleDegrees 3;", "wakeAngleDegrees 1e999;", StringComparison.Ordinal),
            whole.Replace("closingTip;", "octree;", StringComparison.Ordinal), whole.Replace("closingTip;", ";", StringComparison.Ordinal), whole + "mesher closingTip;\n"
        })
        {
            Assert.NotEqual(whole, spoiled);
            Assert.Equal("CFD-MESH-DICT", Assert.Throws<ContractError>(() => StructuredCase.BuildMesh(spoiled, [], TestContext.Current.CancellationToken)).Code);
        }
    }

    /// <summary>
    /// A cancel is heard within one part of the work on each processor: counted in looks for it, and not by a clock. Wherever it comes, no more looks
    /// follow than there are processors. The stages that go over the cells one by one look at each part of them.
    /// </summary>
    [Fact]
    public void ClosingTip_ACancel_IsHeardWithinOnePartOfEachProcessor()
    {
        byte[] source = Wing("closing-sheared-ellipse");
        int all = 0;
        StructuredWingMeshData Build(ClosingTipWork work) => ClosingTipMesh.Make(source, SolvedCellMeters, SolvedDomain, SolvedAngle, work);
        var counted = new ClosingTipWork(TestContext.Current.CancellationToken, _ => Interlocked.Increment(ref all));
        Build(counted);
        foreach (double share in new[] { 0, 0.25, 0.5, 0.75, 1 })
        {
            using var stop = new CancellationTokenSource();
            int at = 1 + (int)(share * (all - 2)), last = 0;
            Assert.ThrowsAny<OperationCanceledException>(() => Build(new ClosingTipWork(stop.Token, number =>
            {
                if (number == at) stop.Cancel();
                int seen;
                while (number > (seen = Volatile.Read(ref last)) && Interlocked.CompareExchange(ref last, number, seen) != seen) { }
            })));
            Assert.InRange(last, at, at + Environment.ProcessorCount);
        }

        const double FirstCell = 2e3 * SolvedCellMeters;
        var wing = new ClosingTipWing(source, TestContext.Current.CancellationToken);
        var surface = ClosingTipSurface.Build(wing, FirstCell, counted);
        var volume = ClosingTipVolume.Build(wing, surface, ClosingTipLayers.March(surface, FirstCell, counted), SolvedDomain, SolvedAngle, FirstCell, counted);
        int before = all, cells = volume.Cells.Length / 8;
        int[] beyond = ClosingTipMesh.Neighbours(volume, counted);
        int between = all;
        ClosingTipMesh.Assemble(volume, beyond, surface, 1, FirstCell, counted);
        // Three walks over the six faces of every cell; then one over the cells and one over their faces for each of the three patches.
        Assert.True(between - before >= 3 * 6 * (cells / ClosingTipWork.Part) && all - between >= (1 + 3 * 6) * (cells / ClosingTipWork.Part), $"{between - before} and {all - between} looks for {cells} cells");
    }

    /// <summary>A cancel in the middle of the work ends it, and each stage looks for one by itself, so that none of them runs on to its end.</summary>
    [Fact]
    public async Task ClosingTip_ACancel_EndsEveryStage()
    {
        byte[] source = Wing("closing-sheared-ellipse");
        using var stop = new CancellationTokenSource();
        var work = Task.Run(() => Build(source, stop.Token), TestContext.Current.CancellationToken);
        await Task.Delay(300, TestContext.Current.CancellationToken);
        Assert.False(work.IsCompleted, "the mesh was made before the cancel");
        await stop.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => work);

        const double FirstCell = 2e3 * SolvedCellMeters;
        var (running, cancelled) = (new ClosingTipWork(TestContext.Current.CancellationToken), new ClosingTipWork(stop.Token));
        var wing = new ClosingTipWing(source, TestContext.Current.CancellationToken);
        var surface = ClosingTipSurface.Build(wing, FirstCell, running);
        var fronts = ClosingTipLayers.March(surface, FirstCell, running);
        foreach (Action stage in new Action[]
        {
            () => _ = new ClosingTipWing(source, stop.Token),
            () => ClosingTipSurface.Build(wing, FirstCell, cancelled),
            () => ClosingTipLayers.March(surface, FirstCell, cancelled),
            () => ClosingTipVolume.Build(wing, surface, fronts, SolvedDomain, SolvedAngle, FirstCell, cancelled),
            () => ClosingTipMesh.RequireNoInvertedCell(surface.Points, [0, 1, 2, 3, 4, 5, 6, 7], wing.Half, cancelled),
            () => ClosingTipFaces.Require(surface.Points, [0, 1, 2, 3, 4, 5, 6, 7], [-1, -1, -1, -1, -1, -1], cancelled)
        }) Assert.ThrowsAny<OperationCanceledException>(stage);
    }

    /// <summary>
    /// The wall of the solved mesh stands 0.0386 mm off the drawing at the trailing edge, where the mesher rounds it by 0.04 mm: seen from the wall and
    /// from the drawing. A node of the tip face that is moved by 0.3 mm is found, and the wing is then flagged.
    /// </summary>
    [Fact]
    public void ClosingTip_TheWall_IsWithinItsRounding_AndAMovedNodeIsFound()
    {
        byte[] source = Wing("closing-sheared-ellipse");
        var cancellation = TestContext.Current.CancellationToken;
        var (wing, surface) = ClosingTipMesh.WallOf(source, SolvedCellMeters, new ClosingTipWork(cancellation));
        string[] regions = [WingShapeDeviation.Inboard, WingShapeDeviation.Nose, WingShapeDeviation.Surface, WingShapeDeviation.TrailingEdge];
        string[] Named(CfdShapeDeviation shape) => [.. shape.Regions.Select(r => r.Region).Order(StringComparer.Ordinal)];
        static string Seen(CfdShapeDeviation shape) => string.Join(", ", shape.Regions.Select(r => FormattableString.Invariant($"{r.Region} {r.MaxMeters * 1e3:0.0000} mm at {r.Eta:0.0000}/{r.ChordFraction:0.000}")));
        var ways = new[] { true, false }.Select(fromWall => WingShapeDeviation.OfClosingTip(source, wing, surface, cancellation, fromWall, !fromWall)).ToArray();
        foreach (var oneWay in ways)
        {
            Assert.Equal(regions, Named(oneWay));
            var edge = oneWay.Regions.Single(r => r.Region == WingShapeDeviation.TrailingEdge);
            Assert.True(Math.Abs(edge.MaxMeters - 3.86e-5) < 5e-6 && edge.ChordFraction > 0.99, Seen(oneWay));
            Assert.True(Math.Abs(WingShapeRule.Worst(oneWay)!.MaxMeters - 3.86e-5) < 5e-6 && !WingShapeRule.Flagged(oneWay), Seen(oneWay));
        }

        // What a run records is the larger of the two ways in every region, to the last bit; each way is the larger one somewhere, so neither can be left out.
        var whole = WingShapeDeviation.MeasureClosingTip(source, SolvedCellMeters, cancellation);
        Assert.Equal(regions, Named(whole));
        double[][] most = [.. ways.Append(whole).Select(shape => regions.Select(name => shape.Regions.Single(r => r.Region == name).MaxMeters).ToArray())];
        string both = $"from the wall: {Seen(ways[0])}; from the drawing: {Seen(ways[1])}";
        Console.WriteLine("CLOSING-TIP " + both);
        Assert.Equal(most[0].Zip(most[1], Math.Max).Select(BitConverter.DoubleToInt64Bits), most[2].Select(BitConverter.DoubleToInt64Bits));
        Assert.True(most[0].Zip(most[1]).Any(m => m.First > m.Second) && most[0].Zip(most[1]).Any(m => m.First < m.Second), both);
        Assert.Equal((WingShapeDeviation.ClosingTipMesher, ClosingTipMesh.Revision, false, null, WingShapeDeviation.MeasureVersion, 4e-5),
            (whole.Mesher, whole.MesherRevision, whole.TipAdapted, whole.CapRatio, whole.MeasureVersion, whole.EdgeRadiusMeters));
        int measures = WingShapeDeviation.Measures;
        Assert.Same(whole, WingShapeDeviation.MeasureClosingTip(source, SolvedCellMeters, cancellation));
        Assert.Equal(measures, WingShapeDeviation.Measures);

        // One node of the rim moved out by 0.3 mm: in the middle of the tip face, on the nose, and at the corner of the trailing edge and the tip face.
        const int Middle = ClosingTipSurface.AcrossRim / 2;
        MeshVector Rim(int cut) => surface.Points[surface.Band(cut, Middle)];
        int face = surface.Side + surface.Chordwise / 2, corner = Enumerable.Range(0, surface.Cuts + 1).Where(cut => Rim(cut).Y > wing.Half - 0.01).MaxBy(cut => Rim(cut).X);
        Assert.InRange(Math.Abs(wing.Trailing(Math.Min(Rim(corner).Y, wing.Half)) - Rim(corner).X), 0, 0.1);      // the true corner, and not the corner of the core's cells, which lies inboard
        int root = Rim(0).X < Rim(surface.Cuts).X ? 0 : surface.Cuts;
        int nose = Enumerable.Range(0, surface.Side).Select(k => Math.Abs(root - k)).MinBy(cut => Math.Abs(Rim(cut).Y - 0.96 * wing.Half));
        MeshVector along = (Rim(nose + 1) - Rim(nose - 1)).Unit(), ahead = new MeshVector(-Math.Abs(along.Y), Math.Abs(along.X), 0).Unit();
        // Out of the corner: between the normal of the face and that of the trailing edge, which closes almost along the face.
        MeshVector ofTrailing = new MeshVector(0.05, wing.Trailing(wing.Half - 0.05) - wing.Trailing(wing.Half), 0).Unit();
        foreach (var (cut, out_, region, eta, tolerance) in new[]
        {
            (face, new MeshVector(0, 1, 0), WingShapeDeviation.Surface, 1.0, 1e-6),
            (nose, ahead, WingShapeDeviation.Nose, 0.96, 1e-5),
            (corner, (ofTrailing + new MeshVector(0, 1, 0)).Unit(), WingShapeDeviation.TrailingEdge, 1.0, 3e-5)      // the corner itself is rounded, so its node starts up to 0.02 mm inside
        })
        {
            MeshVector drawn = Rim(cut);
            surface.Points[surface.Band(cut, Middle)] = drawn + 0.3 * out_;
            var moved = WingShapeDeviation.OfClosingTip(source, wing, surface, cancellation, fromDrawing: false);
            surface.Points[surface.Band(cut, Middle)] = drawn;
            var worst = WingShapeRule.Worst(moved)!;
            Assert.True(WingShapeRule.Flagged(moved) && worst.Region == region && Math.Abs(worst.MaxMeters - 3e-4) < tolerance && Math.Abs(worst.Eta - eta) < 0.01, $"{region}: {Seen(moved)}");
        }
    }

    /// <summary>
    /// A comparison of a tip takes a quarter of the processors in every part of its work, so that it starves no solve beside it (FR-366): the samples,
    /// the search between them, and the wall of the closing tip. Read from the source, since a count of threads hangs on the machine.
    /// </summary>
    [Fact]
    public void Comparison_TakesAQuarterOfTheProcessors_InEveryPart()
    {
        string run = Path.Combine(PlacementTests.RepoRoot(), "src", "CfdWorkbench.Core", "CfdRun");
        string[] side = [.. new[] { "WingShapeDeviation.cs", "WingShapeDeviation.ClosingTip.cs" }.SelectMany(f => File.ReadAllText(Path.Combine(run, f)).Split('\n'))
            .Where(l => l.Contains("Parallel.", StringComparison.Ordinal) || l.Contains("new ClosingTipWork(", StringComparison.Ordinal)).Select(l => l.Trim())];
        Assert.Equal([1, 1, 1, 2, 4, 5], new[] { 1, 4, 7, 8, 16, 20 }.Select(WingShapeDeviation.ShareOf));
        Assert.Contains("MostProcessors => ShareOf(Environment.ProcessorCount)", File.ReadAllText(Path.Combine(run, "WingShapeDeviation.cs")), StringComparison.Ordinal);
        Assert.Equal(3, side.Length);
        Assert.All(side, l => Assert.Contains("MostProcessors", l, StringComparison.Ordinal));
    }

    /// <summary>
    /// The rounding goes into a run's record. A record without it has the hash that the program gave it before the field, and the store takes no radius
    /// that is not a finite positive number, nor a closing-tip wall without one.
    /// </summary>
    [Fact]
    public void ClosingTip_TheRounding_IsRecorded_AndOldRecordsKeepTheirHash()
    {
        using var session = new AuthoringSession();
        session.Reopen(File.ReadAllBytes(Path.Combine(PlacementTests.RepoRoot(), "tests", "fixtures", "cfd-runs", "run-before-deviation.cfdw")));
        var old = session.ReadCfdLedger().Runs.Single().Run;
        string[] names = [WingShapeDeviation.Nose, WingShapeDeviation.Surface, WingShapeDeviation.TrailingEdge, WingShapeDeviation.Inboard];
        var shape = new CfdShapeDeviation(WingShapeDeviation.StructuredMesher, 5, true, null, [.. names.Select((n, i) => new CfdShapeRegion(n, 0.001 / (i + 1), 0.1, 0.5, 0.25))], 1);
        CfdRunRecord With(CfdShapeDeviation? deviation) => CfdRunRecords.Seal(old with { ShapeDeviation = deviation });
        // Taken from the program of commit f3ecaa048, which did not know the field.
        Assert.Equal("d6cf475ce881892fd71919dcd7b4f7b921e27f0262ce8b4b9252b8ea46acb764", With(shape).ContentHash);

        string? Refused(CfdShapeDeviation deviation)
        {
            try { CfdRunRecords.CheckStore(new CfdRecords([old with { ShapeDeviation = deviation }], [], []), _ => true); return null; }
            catch (ContractError e) { return e.Code; }
        }
        var rounded = shape with { Mesher = WingShapeDeviation.ClosingTipMesher, MesherRevision = ClosingTipMesh.Revision, EdgeRadiusMeters = 4e-5 };
        Assert.Null(Refused(shape));
        Assert.Null(Refused(rounded));
        Assert.NotEqual(With(rounded).ContentHash, With(rounded with { EdgeRadiusMeters = 3e-5 }).ContentHash);
        foreach (double radius in new[] { 0, -4e-5, double.NaN, double.PositiveInfinity }) Assert.Equal("DOC-SCHEMA", Refused(rounded with { EdgeRadiusMeters = radius }));
        Assert.Equal("DOC-SCHEMA", Refused(rounded with { EdgeRadiusMeters = null }));
    }

    private static Dictionary<string, string> Hashes(StructuredWingMeshData mesh)
    {
        var files = new Dictionary<string, SHA256>(StringComparer.Ordinal);
        StructuredWingMesh.Write(mesh, name => new StreamWriter(new CryptoStream(Stream.Null, files[name] = SHA256.Create(), CryptoStreamMode.Write), new UTF8Encoding(false), 1 << 20));
        return files.ToDictionary(f => f.Key, f => Convert.ToHexStringLower(f.Value.Hash!), StringComparer.Ordinal);
    }

    /// <summary>The sums of x, y and z over each block of nodes: plain, and then with the weights of sums.py, in which two opposite moves do not cancel.</summary>
    private static double[][] Sums(StructuredWingMeshData mesh) =>
        [.. Enumerable.Range(0, (mesh.Points + Block - 1) / Block).Select(b =>
        {
            var sums = new double[6];
            for (int k = b * Block; k < Math.Min(mesh.Points, (b + 1) * Block); k++)
            {
                double weight = (k - b * Block + 1) * 0.6180339887498949 % 1;
                foreach (var (axis, v) in new[] { (0, mesh.X[k]), (1, mesh.Y[k]), (2, mesh.Z[k]) })
                {
                    sums[axis] += v;
                    sums[axis + 3] += weight * v;
                }
            }
            return sums;
        })];

    /// <summary>The block that is farthest from the reference, or nothing when all are within the tolerance. A sum that is no number is the farthest.</summary>
    private static string WorstSum(double[][] now, double tolerance)
    {
        double[][] held = [.. Lines(Reference).Where(l => l[0] != '#').Select(l => l.Split('\t').Select(v => double.Parse(v, CultureInfo.InvariantCulture)).ToArray())];
        if (held.Length != now.Length) return FormattableString.Invariant($"{now.Length} blocks, {held.Length} in the reference");
        var (block, off) = now.Select((sums, b) => (Block: b, Off: sums.Zip(held[b], (x, y) => Math.Abs(x - y)).Aggregate(0.0, (most, d) => double.IsNaN(d) ? double.PositiveInfinity : Math.Max(most, d)))).MaxBy(b => b.Off);
        return off <= tolerance ? "" : FormattableString.Invariant($"block {block} is off by {off:0.0e0} m in the sum of {Block} nodes");
    }
}
