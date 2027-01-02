namespace CfdWorkbench.Core.CfdRun;

/// <summary>The same measure for the wall of <see cref="ClosingTipMesh"/> (FR-376): it stands on no stations, but is three nets, one round the rim and one on each face.</summary>
public static partial class WingShapeDeviation
{
    /// <summary>The closing-tip mesher's id on a record.</summary>
    public const string ClosingTipMesher = "closing-tip";

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<(string Foil, double FirstLayer), CfdShapeDeviation> closingTips = new();

    /// <summary>
    /// The wall that the closing-tip mesher makes of this wing against its drawing, with the radius of its edges; the wake's angle does not reach the
    /// wall. Refuses what the mesher refuses of the wall. In turn with <see cref="Measure"/>, and as often: once for each wall.
    /// </summary>
    public static CfdShapeDeviation MeasureClosingTip(byte[] source, double firstLayerHeightMeters, CancellationToken cancellation = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        var made = (Identity.Blake3(source), firstLayerHeightMeters);
        if (closingTips.TryGetValue(made, out var known)) return known;
        return InTurn(() =>
        {
            if (closingTips.TryGetValue(made, out known)) return known;
            Interlocked.Increment(ref measures);
            if (closingTips.Count >= KeptMeasures) closingTips.Clear();
            var (wing, surface) = ClosingTipMesh.WallOf(source, firstLayerHeightMeters, new ClosingTipWork(cancellation, processors: Math.Max(1, Environment.ProcessorCount / MaxParallelismDivisor)));
            return closingTips[made] = OfClosingTip(source, wing, surface, cancellation);
        }, cancellation);
    }

    /// <summary>The measure of a wall in hand. A check asks for one of the two ways.</summary>
    internal static CfdShapeDeviation OfClosingTip(byte[] source, ClosingTipWing wing, ClosingTipSurface surface, CancellationToken cancellation = default, bool fromWall = true, bool fromDrawing = true)
    {
        Net NetOf(int rows, int columns, Func<int, int, int> node)
        {
            MeshVector[][] points = [.. Enumerable.Range(0, rows).Select(r => Enumerable.Range(0, columns).Select(i => surface.Points[node(r, i)]).ToArray())];
            return new Net([.. points.Select(row => row.Select(p => new Vec(p.X * 1e-3, p.Y * 1e-3, p.Z * 1e-3)).ToArray())], [], [], false,
                [.. points.Select(row => row.Select(PlaceOf).ToArray())]);
        }
        (double Eta, double Chord) PlaceOf(MeshVector p)
        {
            double y = Math.Clamp(p.Y, 0, wing.Half), nose = wing.Leading(y);
            return (y / wing.Half, Math.Clamp((p.X - nose) / (wing.Trailing(y) - nose), 0, 1));
        }
        int across = surface.Chordwise + 1, along = surface.Side + 1;
        Net[] wall = [NetOf(surface.Cuts + 1, ClosingTipSurface.AcrossRim + 1, surface.Band), .. new[] { true, false }.Select(upper => NetOf(across, along, (a, b) => surface.Core(upper, a, b)))];
        return Between(source, wall, new CfdShapeDeviation(ClosingTipMesher, ClosingTipMesh.Revision, false, null, [], MeasureVersion, ClosingTipMesh.EdgeRadiusMm * 1e-3),
            cancellation, fromWall, fromDrawing);
    }
}
