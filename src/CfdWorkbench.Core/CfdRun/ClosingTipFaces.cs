using System.Globalization;

namespace CfdWorkbench.Core.CfdRun;

/// <summary>
/// The look at the faces of a closing-tip mesh that is otherwise whole, by the two lines on which the proof program refuses one
/// (docs/proof/closing-tip-mesh/mesher, MESH-TETS and MESH-ANGLE). The mesh gate stays as it is and comes after.
/// </summary>
internal static class ClosingTipFaces
{
    /// <summary>Degrees between a face's normal and the line of its two cells' centres: under the gate's 70, and held by Ruling 465.</summary>
    public const double MostAngle = 65;

    /// <param name="beyond">For each of the six faces of every cell, the cell beyond it, or a negative number on the boundary.</param>
    public static void Require(MeshVector[] points, int[] cells, int[] beyond, ClosingTipWork work)
    {
        var centres = new MeshVector[cells.Length / 8];
        work.Each(centres.Length, c => centres[c] = CentreOf(points, cells, c));
        int split = 0, firstSplit = int.MaxValue, leaning = 0, most = int.MaxValue;
        double largest = 0;
        var gate = new Lock();
        work.Each(centres.Length, c =>
        {
            for (int f = 6 * c; f < 6 * c + 6; f++)
            {
                int other = beyond[f];
                if (other >= 0 && other < c) continue;      // seen from the other cell
                var (centre, area) = FaceOf(points, cells, f);
                if (SplitsBadly(points, ClosingTipMesh.Nodes(cells, f), centre, centres[c], other >= 0 ? centres[other] : null))
                    lock (gate) (split, firstSplit) = (split + 1, Math.Min(firstSplit, f));
                if (other < 0) continue;
                double angle = ClosingTipSurface.Degrees(Math.Acos(Math.Clamp((centres[other] - centres[c]).Unit().Dot(area.Unit()), -1, 1)));
                if (angle <= MostAngle) continue;
                if (double.IsNaN(angle)) angle = 180;
                lock (gate)
                {
                    leaning++;
                    // The first of the largest, whichever processor comes first.
                    if (angle > largest || angle == largest && f < most) (largest, most) = (angle, f);
                }
            }
        });
        if (split > 0) throw ClosingTipMesh.Refused(string.Create(CultureInfo.InvariantCulture, $"{split} faces of its cells split into folded tetrahedra, the first {Place(firstSplit)}"));
        if (leaning > 0) throw ClosingTipMesh.Refused(string.Create(CultureInfo.InvariantCulture, $"{leaning} faces lean over the {MostAngle} degrees that it allows, the most by {largest:0.0} degrees {Place(most)}"));

        string Place(int face)
        {
            MeshVector at = FaceOf(points, cells, face).Centre;
            return string.Create(CultureInfo.InvariantCulture, $"at x {at.X:0.0}, y {at.Y:0.0}, z {at.Z:0.0} mm");
        }
    }

    /// <summary>The cell's centre as OpenFOAM takes it: of the pyramids from the mean of its faces' centres.</summary>
    private static MeshVector CentreOf(MeshVector[] points, int[] cells, int cell)
    {
        Span<(MeshVector Centre, MeshVector Area)> faces = stackalloc (MeshVector, MeshVector)[6];
        MeshVector mean = default, sum = default;
        double volume = 0;
        for (int e = 0; e < 6; e++)
        {
            faces[e] = FaceOf(points, cells, 6 * cell + e);
            mean += 1 / 6.0 * faces[e].Centre;
        }
        foreach (var (centre, area) in faces)
        {
            double v = area.Dot(centre - mean);
            sum += v * (0.75 * centre + 0.25 * mean);
            volume += v;
        }
        return volume > 0 ? 1 / volume * sum : mean;
    }

    /// <summary>The face's centre and its area vector, out of the cell that it is counted with: of the four triangles on the mean of its corners.</summary>
    private static (MeshVector Centre, MeshVector Area) FaceOf(MeshVector[] points, int[] cells, int face)
    {
        var (a, b, c, d) = ClosingTipMesh.Nodes(cells, face);
        Span<MeshVector> corners = [points[a], points[b], points[c], points[d]];
        MeshVector mean = 0.25 * (corners[0] + corners[1] + corners[2] + corners[3]), sum = default, at = default;
        double all = 0;
        for (int k = 0; k < 4; k++)
        {
            MeshVector p = corners[k], q = corners[(k + 1) % 4], normal = (q - p).Cross(mean - p);
            double size = normal.Length;
            sum += normal;
            all += size;
            at += size * (p + q + mean);
        }
        return (all > 0 ? 1 / (3 * all) * at : mean, 0.5 * sum);
    }

    /// <summary>
    /// checkMesh's look at a face's tetrahedra (polyMeshTetDecomposition::checkFaceTets): those on the face's centre, then a corner from which the split
    /// serves both cells. The quality of one is that of <see cref="StructuredMeshQuality"/>.
    /// </summary>
    private static bool SplitsBadly(MeshVector[] points, (int A, int B, int C, int D) nodes, MeshVector centre, MeshVector owner, MeshVector? neighbour)
    {
        const double Least = 1e-15;
        Span<MeshVector> corners = [points[nodes.A], points[nodes.B], points[nodes.C], points[nodes.D]];
        static (double, double, double) At(MeshVector v) => (v.X, v.Y, v.Z);
        static double Quality(MeshVector a, MeshVector b, MeshVector c, MeshVector d) => StructuredMeshQuality.Quality(At(a), At(b), At(c), At(d));
        for (int k = 0; k < 4; k++)
        {
            if (!(Quality(corners[k], corners[(k + 1) % 4], centre, owner) <= -Least)) return true;
            if (neighbour is { } n && !(Quality(corners[k], corners[(k + 1) % 4], centre, n) >= Least)) return true;
        }
        for (int from = 0; from < 4; from++)
        {
            double worst = double.MaxValue;
            for (int k = 1; k < 3; k++)
            {
                MeshVector one = corners[(from + k) % 4], two = corners[(from + k + 1) % 4];
                worst = Math.Min(worst, Quality(owner, corners[from], one, two));
                if (neighbour is { } n) worst = Math.Min(worst, Quality(n, corners[from], two, one));
            }
            if (worst > Least) return false;
        }
        return true;
    }
}
