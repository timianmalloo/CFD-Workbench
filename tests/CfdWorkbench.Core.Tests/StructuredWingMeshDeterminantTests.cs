using CfdWorkbench.Core.CfdRun;
using static CfdWorkbench.Core.Tests.IdentityTests;

namespace CfdWorkbench.Core.Tests;

/// <summary>The determinant of a structured cell against values worked by hand (docs/proof/structured-determinant).</summary>
internal static class StructuredWingMeshDeterminantTests
{
    internal static void Run()
    {
        Check("StructuredDeterminant_Cube_IsOneAtEverySizeAndAspect", Cube);
        Check("StructuredDeterminant_ShearedTaperedTwistedInverted_HandValues", HandValues);
        Check("StructuredDeterminant_WedgeCutAndUnknownCells_CountedAndNamed", Kinds);
    }

    private static readonly (double X, double Y)[] Square = [(0, 0), (1, 0), (1, 1), (0, 1)];

    /// <summary>One prism cell: a cap at z = 0, the same cap at z = <paramref name="height"/> after <paramref name="move"/>. Every face points out of the cell, which owns it.</summary>
    private static PolyMeshData Prism((double X, double Y)[] cap, double height = 1, Func<double, double, (double X, double Y)>? move = null, bool mirrored = false)
    {
        int n = cap.Length;
        var top = cap.Select(p => move?.Invoke(p.X, p.Y) ?? p);
        double sign = mirrored ? -1 : 1;
        (double, double, double)[] points = [.. cap.Select(p => (sign * p.X, p.Y, 0.0)), .. top.Select(p => (sign * p.X, p.Y, height))];
        int[][] faces =
        [
            [.. Enumerable.Range(0, n).Reverse()], [.. Enumerable.Range(n, n)],
            .. Enumerable.Range(0, n).Select(i => new[] { i, (i + 1) % n, n + (i + 1) % n, n + i })
        ];
        return new PolyMeshData(points, faces, new int[faces.Length], [], "");
    }

    private static void Expect(string what, PolyMeshData mesh, StructuredCellKind kind, double relative, double scaled)
    {
        var m = StructuredDeterminant.Measure(mesh);
        if (m.Kind[0] != kind || !(Math.Abs(m.Relative[0] - relative) <= 1e-12) || !(Math.Abs(m.Scaled[0] - scaled) <= 1e-12))
            throw new InvalidOperationException(FormattableString.Invariant(
                $"{what}: expected {kind}, relative {relative}, scaled {scaled}; actual {m.Kind[0]}, {m.Relative[0]:R}, {m.Scaled[0]:R}"));
    }

    private static void Cube()
    {
        Expect("a unit cube", Prism(Square), StructuredCellKind.Hexahedron, 1, 1);
        Expect("a cube of side 2", Prism([(0, 0), (2, 0), (2, 2), (0, 2)], 2), StructuredCellKind.Hexahedron, 1, 1);
        // The layer cell OpenFOAM's own cell determinant refuses for its aspect ratio alone (ADR-0012, DR-F3-1).
        Expect("a slab 1000 times as wide as it is high", Prism(Square, 1e-3), StructuredCellKind.Hexahedron, 1, 1);
    }

    private static void HandValues()
    {
        // The top slides by its own height: a parallelepiped, one determinant everywhere, so the relative value is 1. The upright edge is
        // (1, 0, 1), of length sqrt 2, so every corner's unit edges span 1 / sqrt 2.
        Expect("sheared by 45 degrees", Prism(Square, move: (x, y) => (x + 1, y)), StructuredCellKind.Hexahedron, 1, 1 / Math.Sqrt(2));

        // A cap whose far side is half as long: the determinant follows the width, 1 at y = 0 and 0.5 at y = 1. The slant edge is (-0.5, 1), of
        // length sqrt 1.25, and spans 1 / sqrt 1.25 with either side it meets.
        Expect("tapered to half", Prism([(0, 0), (1, 0), (0.5, 1), (0, 1)]), StructuredCellKind.Hexahedron, 0.5, 1 / Math.Sqrt(1.25));

        // The top turned by 90 degrees about the axis. At every corner the cap is a unit square and the rise is 1: determinant 1 at all eight.
        // Half way up the cap has shrunk by cos 45 degrees in both directions: 0.5. Only the middle positions see it. A corner's upright edge
        // runs one side along and 1 up, so sqrt 2 long: 1 / sqrt 2.
        Expect("top turned by 90 degrees", Prism([(-0.5, -0.5), (0.5, -0.5), (0.5, 0.5), (-0.5, 0.5)], move: (x, y) => (-y, x)),
            StructuredCellKind.Hexahedron, 0.5, 1 / Math.Sqrt(2));

        // The corner (1, 1) pushed in to (0.25, 0.25), past the diagonal. The determinant at the four corners is 1 at (0, 0), 0.25 at both
        // neighbours, and at the pushed corner (0.25, -0.75) x (-0.75, 0.25) = 0.0625 - 0.5625 = -0.5. Its unit edges: -0.5 / 0.625 = -0.8.
        Expect("one corner pushed through", Prism([(0, 0), (1, 0), (0.25, 0.25), (0, 1)]), StructuredCellKind.Hexahedron, -0.5, -0.8);

        // A mirrored cube with the faces' order kept: every determinant is the cube's, negative.
        Expect("inside out", Prism(Square, mirrored: true), StructuredCellKind.Hexahedron, -1, -1);
    }

    private static void Kinds()
    {
        // A right triangle's corners span sin 90, sin 45, sin 45; over sin 60.
        Expect("a wedge", Prism([(0, 0), (1, 0), (0, 1)]), StructuredCellKind.Wedge, 1, Math.Sqrt(0.5) / Math.Sqrt(0.75));

        // The unit cube beside a column twice as fine: the side x = 1 is two faces, and the sides that meet it carry its middle points 8 and 9.
        var cube = Prism(Square);
        (double, double, double)[] points = [.. cube.Points, (1, 0, 0.5), (1, 1, 0.5)];
        int[][] faces = [[3, 2, 1, 0], [4, 5, 6, 7], [0, 1, 8, 5, 4], [1, 2, 9, 8], [8, 9, 6, 5], [2, 3, 7, 6, 9], [3, 0, 4, 7]];
        Expect("a cube beside a finer column", new PolyMeshData(points, faces, new int[7], [], ""), StructuredCellKind.CutHexahedron, 1, 1);

        // A pyramid has no second cap: it is named, not skipped and not given a number.
        var pyramid = StructuredDeterminant.Measure(new PolyMeshData([(0, 0, 0), (1, 0, 0), (1, 1, 0), (0, 1, 0), (0.5, 0.5, 1)],
            [[3, 2, 1, 0], [0, 1, 4], [1, 2, 4], [2, 3, 4], [3, 0, 4]], new int[5], [], ""));
        if (pyramid.Kind[0] != StructuredCellKind.Other || !double.IsNaN(pyramid.Relative[0]) || !double.IsNaN(pyramid.Scaled[0]))
            throw new InvalidOperationException($"a pyramid reads {pyramid.Kind[0]}, {pyramid.Relative[0]}");

        // Two cubes that share a face: the second one sees the face from its other side and is not inside out.
        var two = StructuredDeterminant.Measure(new PolyMeshData(
            [.. cube.Points, (0, 0, 2), (1, 0, 2), (1, 1, 2), (0, 1, 2)],
            [[4, 5, 6, 7], [3, 2, 1, 0], [0, 1, 5, 4], [1, 2, 6, 5], [2, 3, 7, 6], [3, 0, 4, 7],
                [8, 9, 10, 11], [4, 5, 9, 8], [5, 6, 10, 9], [6, 7, 11, 10], [7, 4, 8, 11]],
            [0, 0, 0, 0, 0, 0, 1, 1, 1, 1, 1], [1], ""));
        if (two.Relative is not [1, 1]) throw new InvalidOperationException($"two cubes read {string.Join(", ", two.Relative)}");
    }
}
