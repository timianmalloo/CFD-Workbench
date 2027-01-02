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

    /// <summary>
    /// The solved wing and the one in the family differ in the name of the foil alone: with that name written in, the file is the solved one to the
    /// byte. Connectivity has to be the solved one everywhere. The coordinates are it to the last digit on ARM64, where the mesh was made; elsewhere
    /// the last digits may differ, and the sums of each block of nodes are held.
    /// </summary>
    [Fact]
    public void ClosingTip_IsTheMeshThatWasSolved()
    {
        byte[] source = Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(Wing("closing-sheared-ellipse")).Replace("foil \"Sheared ellipse\"", "foil \"SweptInflectedSurf spike\"", StringComparison.Ordinal));
        Assert.Equal(SolvedInput, Convert.ToHexStringLower(SHA256.HashData(source)));

        var mesh = Build(source, TestContext.Current.CancellationToken);

        Assert.Equal((6_692_612, 6_822_816, 20_207_734), (mesh.Cells, mesh.Points, mesh.Faces));
        var solved = Lines(Path.Combine(PlacementTests.RepoRoot(), "docs", "proof", "closing-tip-mesh", "first-solve", "sha256.txt"))
            .Select(l => l.Split("  ")).Where(l => l[1].StartsWith("constant/polyMesh/", StringComparison.Ordinal)).ToDictionary(l => l[1].Split('/')[^1], l => l[0]);
        var made = Hashes(mesh);
        Assert.Equal(["boundary", "faces", "neighbour", "owner", "points"], solved.Keys.Order(StringComparer.Ordinal));
        foreach (string file in new[] { "faces", "owner", "neighbour", "boundary" }) Assert.True(solved[file] == made[file], $"{file} is not that of the solved mesh");
        Assert.Equal("", WorstSum(Sums(mesh), SumTolerance));
        if (RuntimeInformation.ProcessArchitecture == Architecture.Arm64) Assert.True(solved["points"] == made["points"], "points is not that of the solved mesh");

        // The two instruments see a node that is moved by 0.01 mm, and two cells exchanged.
        mesh.Z[4_000_000] += 1e-5;
        Assert.Contains("block 244", WorstSum(Sums(mesh), SumTolerance), StringComparison.Ordinal);
        mesh.Z[4_000_000] = double.NaN;
        Assert.Contains("block 244", WorstSum(Sums(mesh), SumTolerance), StringComparison.Ordinal);
        (mesh.Owner[0], mesh.Owner[^1]) = (mesh.Owner[^1], mesh.Owner[0]);
        Assert.NotEqual(solved["owner"], Hashes(mesh)["owner"]);
    }

    /// <summary>Bell's tip turns in 2 mm: above its front corner the cells fold, and no mesh of it may leave the mesher. Tapered folds on the wall already.</summary>
    [Theory]
    [InlineData("recipe-Bell", "cells are folded, the nearest")]
    [InlineData("recipe-Tapered", "cells of its surface mesh fold")]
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
        static void Inspect(MeshVector[] points, int[] cell) => ClosingTipMesh.RequireNoInvertedCell(points, cell, 10, new ParallelOptions());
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
        var (running, cancelled) = (new ParallelOptions(), new ParallelOptions { CancellationToken = stop.Token });
        var wing = new ClosingTipWing(source, TestContext.Current.CancellationToken);
        var surface = ClosingTipSurface.Build(wing, FirstCell, running);
        var fronts = ClosingTipLayers.March(surface, FirstCell, running);
        foreach (Action stage in new Action[]
        {
            () => _ = new ClosingTipWing(source, stop.Token),
            () => ClosingTipSurface.Build(wing, FirstCell, cancelled),
            () => ClosingTipLayers.March(surface, FirstCell, cancelled),
            () => ClosingTipVolume.Build(wing, surface, fronts, SolvedDomain, SolvedAngle, cancelled),
            () => ClosingTipMesh.RequireNoInvertedCell(surface.Points, [0, 1, 2, 3, 4, 5, 6, 7], wing.Half, cancelled)
        }) Assert.ThrowsAny<OperationCanceledException>(stage);
    }

    private static Dictionary<string, string> Hashes(StructuredWingMeshData mesh)
    {
        var files = new Dictionary<string, SHA256>(StringComparer.Ordinal);
        StructuredWingMesh.Write(mesh, name => new StreamWriter(new CryptoStream(Stream.Null, files[name] = SHA256.Create(), CryptoStreamMode.Write), new UTF8Encoding(false), 1 << 20));
        return files.ToDictionary(f => f.Key, f => Convert.ToHexStringLower(f.Value.Hash!), StringComparer.Ordinal);
    }

    /// <summary>The sum of x, y and z over each block of nodes.</summary>
    private static double[][] Sums(StructuredWingMeshData mesh) =>
        [.. Enumerable.Range(0, (mesh.Points + Block - 1) / Block).Select(b => new[] { mesh.X, mesh.Y, mesh.Z }.Select(axis => axis.Skip(b * Block).Take(Block).Aggregate(0.0, (sum, v) => sum + v)).ToArray())];

    /// <summary>The block that is farthest from the reference, or nothing when all are within the tolerance. A sum that is no number is the farthest.</summary>
    private static string WorstSum(double[][] now, double tolerance)
    {
        double[][] held = [.. Lines(Reference).Where(l => l[0] != '#').Select(l => l.Split('\t').Select(v => double.Parse(v, CultureInfo.InvariantCulture)).ToArray())];
        if (held.Length != now.Length) return FormattableString.Invariant($"{now.Length} blocks, {held.Length} in the reference");
        var (block, off) = now.Select((sums, b) => (Block: b, Off: sums.Zip(held[b], (x, y) => Math.Abs(x - y)).Aggregate(0.0, (most, d) => double.IsNaN(d) ? double.PositiveInfinity : Math.Max(most, d)))).MaxBy(b => b.Off);
        return off <= tolerance ? "" : FormattableString.Invariant($"block {block} is off by {off:0.0e0} m in the sum of {Block} nodes");
    }
}
