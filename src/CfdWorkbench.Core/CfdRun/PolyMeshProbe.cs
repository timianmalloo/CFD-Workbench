using System.Globalization;
using System.Text.RegularExpressions;

namespace CfdWorkbench.Core.CfdRun;

/// <summary>The ASCII polyMesh files the probe reads (constant/polyMesh/points, faces, owner, neighbour, boundary).</summary>
public sealed record PolyMeshText(string Points, string Faces, string Owner, string Neighbour, string Boundary);

/// <summary>A polyMesh read into arrays; the boundary file stays text (a few hundred bytes).</summary>
public sealed record PolyMeshData((double X, double Y, double Z)[] Points, int[][] Faces, int[] Owner, int[] Neighbour, string Boundary);

/// <summary>
/// The wall-layer measurement of one patch, taken from the mesh itself (Ruling 315 R2-R4), so it is the same for every
/// mesher: snappyHexMesh, cfMesh or an imported mesh. One column starts at each patch face and walks into the domain
/// through prism-like cells (n side quads and two n-gon caps); a cell is a layer cell while its height is below
/// <see cref="PolyMeshProbe.LayerAspectLimit"/> times the square root of its wall-side cap area.
/// </summary>
public sealed record WallLayerReport(
    int Faces,
    double AtLeast20Fraction,
    double AtLeast10Fraction,
    double MeanLayers,
    int MinLayers,
    double ExpansionRatioP95,
    double ExpansionRatioMax,
    double FirstLayerHeightMedian,
    double FirstLayerHeightMax,
    IReadOnlyList<RegionLayerCoverage> Regions,
    bool DeterminantSplitComputed,
    double MinDeterminantLayer,
    double MinDeterminantCore,
    double LayerFractionBelowDeterminantLimit,
    double CoreFractionBelowDeterminantLimit);

/// <summary>Pure polyMesh readers and the wall-layer probe. Every reader fails closed (null, never a default).</summary>
public static class PolyMeshProbe
{
    /// <summary>Height / sqrt(cap area) below which a prism-like cell counts as a layer cell (Flagged: an engineering choice).</summary>
    public const double LayerAspectLimit = 0.5;

    /// <summary>Chordwise fraction of each spanwise strip that counts as the leading or trailing edge region (Flagged).</summary>
    public const double EdgeRegionFraction = 0.05;

    /// <summary>Spanwise fraction at each end that counts as the root or tip region (Flagged).</summary>
    public const double EndRegionFraction = 0.02;

    private const int SpanStrips = 50;
    private const int MaxColumnCells = 400;

    /// <summary>Measures the wall layers on <paramref name="patch"/>. Null when the mesh or the patch cannot be read.</summary>
    public static WallLayerReport? MeasureWallLayers(PolyMeshText mesh, string? cellDeterminantField = null, string patch = "wing")
    {
        ArgumentNullException.ThrowIfNull(mesh);
        return Read(mesh) is { } data ? MeasureWallLayers(data, cellDeterminantField, patch) : null;
    }

    /// <summary>The text files parsed into arrays; null when any of them cannot be read.</summary>
    public static PolyMeshData? Read(PolyMeshText mesh)
    {
        ArgumentNullException.ThrowIfNull(mesh);
        return Read(new StringReader(mesh.Points), new StringReader(mesh.Faces), new StringReader(mesh.Owner), new StringReader(mesh.Neighbour), mesh.Boundary);
    }

    /// <summary>
    /// The files read as they stream: a caller opens them (the run substrate opens a case's constant/polyMesh), and none is
    /// held whole. Read whole into strings, the 11.6 M-cell faces file (1.23 GB) passed .NET's string limit and the gate threw
    /// instead of measuring (FR-074). Null when any of them cannot be read.
    /// </summary>
    public static PolyMeshData? Read(TextReader points, TextReader faces, TextReader owner, TextReader neighbour, string boundary) =>
        ParsePoints(points) is { } p && ParseFaces(faces) is { } f && ParseLabelList(owner) is { } o && ParseLabelList(neighbour) is { } n
            ? new PolyMeshData(p, f, o, n, boundary)
            : null;

    /// <summary>Measures the wall layers on <paramref name="patch"/> of a mesh already read. Null when the patch cannot be read.</summary>
    public static WallLayerReport? MeasureWallLayers(PolyMeshData mesh, string? cellDeterminantField = null, string patch = "wing")
    {
        ArgumentNullException.ThrowIfNull(mesh);
        var (points, faces, owner, neighbour) = (mesh.Points, mesh.Faces, mesh.Owner, mesh.Neighbour);
        var range = PatchRange(mesh.Boundary, patch);
        if (range is null) return null;
        if (owner.Length != faces.Length || neighbour.Length > faces.Length) return null;
        var (start, count) = range.Value;
        if (count == 0 || start + count > faces.Length) return null;
        // A one-cell-deep 2D mesh (an empty patch): a layer cell is measured against its wall edge in the plane, not against
        // the square root of a cap whose area is set by the arbitrary depth (Ruling 317, R3 as it applies to 2D).
        return Measure(points, faces, owner, neighbour, start, count, EmptyDepth(mesh.Boundary, faces, points), cellDeterminantField);
    }

    /// <summary>
    /// The same measurement over a 3D mesh already in memory (no empty patch): the wall patch is faces
    /// <paramref name="start"/> to <paramref name="start"/> + <paramref name="count"/>. A mesher's own test measures what the
    /// gate will, without writing and parsing millions of faces as text.
    /// </summary>
    public static WallLayerReport? MeasureWallLayers((double X, double Y, double Z)[] points, int[][] faces, int[] owner, int[] neighbour,
        int start, int count)
    {
        ArgumentNullException.ThrowIfNull(points);
        ArgumentNullException.ThrowIfNull(faces);
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(neighbour);
        if (owner.Length != faces.Length || neighbour.Length > faces.Length) return null;
        if (count == 0 || start < 0 || start + count > faces.Length) return null;
        return Measure(points, faces, owner, neighbour, start, count, depth: null, cellDeterminantField: null);
    }

    private static WallLayerReport Measure((double X, double Y, double Z)[] points, int[][] faces, int[] owner, int[] neighbour,
        int start, int count, double? depth, string? cellDeterminantField)
    {
        int nCells = 0;
        foreach (int c in owner) nCells = Math.Max(nCells, c + 1);
        // cfMesh pads neighbour to nFaces with -1 for boundary faces (configuration 3); -1 is "no neighbour".
        foreach (int c in neighbour) nCells = Math.Max(nCells, c + 1);
        var cellStart = new int[nCells + 1];
        foreach (int c in owner) cellStart[c + 1]++;
        foreach (int c in neighbour) if (c >= 0) cellStart[c + 1]++;
        for (int i = 0; i < nCells; i++) cellStart[i + 1] += cellStart[i];
        var cellFaces = new int[cellStart[nCells]];
        var fill = (int[])cellStart.Clone();
        for (int f = 0; f < owner.Length; f++) cellFaces[fill[owner[f]]++] = f;
        for (int f = 0; f < neighbour.Length; f++) if (neighbour[f] >= 0) cellFaces[fill[neighbour[f]]++] = f;

        var isLayerCell = new bool[nCells];
        var layers = new int[count];
        var firstHeights = new List<double>(count);
        var ratios = new List<double>(count);
        var centres = new (double X, double Y, double Z)[count];
        for (int i = 0; i < count; i++)
        {
            int wall = start + i;
            centres[i] = Centroid(faces[wall], points);
            var heights = Column(wall, faces, points, owner, neighbour, cellStart, cellFaces, isLayerCell, depth);
            layers[i] = heights.Count;
            if (heights.Count > 0) firstHeights.Add(heights[0]);
            if (heights.Count > 1) ratios.Add(MaxAdjacentRatio(heights));
        }

        var regions = Regions(centres, layers, twoDimensional: depth is not null);
        var (split, minLayer, minCore, fracLayer, fracCore) = DeterminantSplit(cellDeterminantField, isLayerCell);
        firstHeights.Sort();
        ratios.Sort();
        return new WallLayerReport(
            Faces: count,
            AtLeast20Fraction: layers.Count(l => l >= 20) / (double)count,
            AtLeast10Fraction: layers.Count(l => l >= 10) / (double)count,
            MeanLayers: layers.Average(),
            MinLayers: layers.Min(),
            ExpansionRatioP95: ratios.Count > 0 ? Percentile(ratios, 0.95) : double.NaN,
            ExpansionRatioMax: ratios.Count > 0 ? ratios[^1] : double.NaN,
            FirstLayerHeightMedian: firstHeights.Count > 0 ? Percentile(firstHeights, 0.5) : double.NaN,
            FirstLayerHeightMax: firstHeights.Count > 0 ? firstHeights[^1] : double.NaN,
            Regions: regions,
            DeterminantSplitComputed: split,
            MinDeterminantLayer: minLayer,
            MinDeterminantCore: minCore,
            LayerFractionBelowDeterminantLimit: fracLayer,
            CoreFractionBelowDeterminantLimit: fracCore);
    }

    /// <summary>The largest ratio of adjacent layer heights in one column, growth or shrink (lens F2).</summary>
    private static double MaxAdjacentRatio(List<double> heights)
    {
        double max = 1.0;
        for (int k = 1; k < heights.Count; k++)
        {
            double r = heights[k] / heights[k - 1];
            max = Math.Max(max, Math.Max(r, 1.0 / r));
        }
        return max;
    }

    /// <summary>The heights of the layer cells above one wall face, nearest the wall first.</summary>
    private static List<double> Column(int wall, int[][] faces, (double X, double Y, double Z)[] points, int[] owner, int[] neighbour,
        int[] cellStart, int[] cellFaces, bool[] isLayerCell, double? depth)
    {
        var heights = new List<double>();
        int current = wall;
        int cell = owner[wall];
        for (int step = 0; step < MaxColumnCells; step++)
        {
            int[] cap = faces[current];
            int n = cap.Length;
            int from = cellStart[cell], to = cellStart[cell + 1];
            if (to - from != n + 2) break;
            int opposite = -1;
            bool prism = true;
            for (int k = from; k < to; k++)
            {
                int f = cellFaces[k];
                if (f == current) continue;
                if (faces[f].Length == n && Disjoint(faces[f], cap)) { if (opposite >= 0) { prism = false; break; } opposite = f; }
                else if (faces[f].Length != 4) { prism = false; break; }
            }
            if (!prism || opposite < 0) break;
            var a = Centroid(cap, points);
            var b = Centroid(faces[opposite], points);
            double h = Math.Sqrt((b.X - a.X) * (b.X - a.X) + (b.Y - a.Y) * (b.Y - a.Y) + (b.Z - a.Z) * (b.Z - a.Z));
            double size = depth is { } d ? Area(cap, points) / d : Math.Sqrt(Area(cap, points));
            if (!(h < LayerAspectLimit * size)) break;
            heights.Add(h);
            isLayerCell[cell] = true;
            if (opposite >= neighbour.Length || neighbour[opposite] < 0) break;
            cell = owner[opposite] == cell ? neighbour[opposite] : owner[opposite];
            current = opposite;
        }
        return heights;
    }

    /// <summary>Leading edge, trailing edge, tip and root regions from the patch's own face centres (spanwise strips).</summary>
    private static IReadOnlyList<RegionLayerCoverage> Regions((double X, double Y, double Z)[] centres, int[] layers, bool twoDimensional)
    {
        double minY = centres.Min(c => c.Y), maxY = centres.Max(c => c.Y);
        double span = maxY - minY;
        var stripMin = Enumerable.Repeat(double.PositiveInfinity, SpanStrips).ToArray();
        var stripMax = Enumerable.Repeat(double.NegativeInfinity, SpanStrips).ToArray();
        int Strip(double y) => span > 0 ? Math.Clamp((int)((y - minY) / span * SpanStrips), 0, SpanStrips - 1) : 0;
        foreach (var c in centres)
        {
            int s = Strip(c.Y);
            stripMin[s] = Math.Min(stripMin[s], c.X);
            stripMax[s] = Math.Max(stripMax[s], c.X);
        }
        var members = new Dictionary<string, List<int>>(StringComparer.Ordinal)
        {
            ["leading-edge"] = [], ["trailing-edge"] = []
        };
        // A 2D section has no tip and no root: its wall patch is one strip (Ruling 317).
        if (!twoDimensional) { members["tip"] = []; members["root"] = []; }
        for (int i = 0; i < centres.Length; i++)
        {
            var c = centres[i];
            int s = Strip(c.Y);
            double chord = stripMax[s] - stripMin[s];
            double xi = chord > 0 ? (c.X - stripMin[s]) / chord : 0.5;
            if (xi <= EdgeRegionFraction) members["leading-edge"].Add(layers[i]);
            if (xi >= 1.0 - EdgeRegionFraction) members["trailing-edge"].Add(layers[i]);
            if (twoDimensional) continue;
            if (c.Y >= maxY - EndRegionFraction * span) members["tip"].Add(layers[i]);
            if (c.Y <= minY + EndRegionFraction * span) members["root"].Add(layers[i]);
        }
        return [.. members.Select(m => m.Value.Count == 0
            ? new RegionLayerCoverage(m.Key, 0, 0.0, 0.0, 0)
            : new RegionLayerCoverage(m.Key, m.Value.Min(), m.Value.Count(l => l >= 20) / (double)m.Value.Count,
                m.Value.Count(l => l >= 10) / (double)m.Value.Count, m.Value.Count))];
    }

    private static (bool, double, double, double, double) DeterminantSplit(string? field, bool[] isLayerCell)
    {
        double[]? det = field is null ? null : ParseScalarInternalField(field);
        if (det is null || det.Length != isLayerCell.Length) return (false, double.NaN, double.NaN, double.NaN, double.NaN);
        double minLayer = double.PositiveInfinity, minCore = double.PositiveInfinity;
        int nLayer = 0, nCore = 0, lowLayer = 0, lowCore = 0;
        for (int c = 0; c < det.Length; c++)
        {
            bool low = det[c] < MeshGateEvaluator.MinOpenFoamDeterminantLimit;
            if (isLayerCell[c]) { nLayer++; minLayer = Math.Min(minLayer, det[c]); if (low) lowLayer++; }
            else { nCore++; minCore = Math.Min(minCore, det[c]); if (low) lowCore++; }
        }
        return (true,
            nLayer > 0 ? minLayer : double.NaN, nCore > 0 ? minCore : double.NaN,
            nLayer > 0 ? lowLayer / (double)nLayer : double.NaN, nCore > 0 ? lowCore / (double)nCore : double.NaN);
    }

    /// <summary>The internalField of an ASCII volScalarField (nonuniform List or uniform needs the cell count, so null).</summary>
    public static double[]? ParseScalarInternalField(string text)
    {
        int at = text.IndexOf("internalField", StringComparison.Ordinal);
        if (at < 0) return null;
        var m = InternalList.Match(text, at);
        if (!m.Success || m.Index > at + 200) return null;
        return ReadNumbers(text, m.Index + m.Length, int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture));
    }

    /// <summary>An ASCII labelList (owner, neighbour): the first "N (" after the FoamFile header.</summary>
    public static int[]? ParseLabelList(string text) => ParseLabelList(new StringReader(text));

    /// <inheritdoc cref="ParseLabelList(string)"/>
    public static int[]? ParseLabelList(TextReader text)
    {
        var r = new FoamListReader(text);
        if (r.ListCount() is not { } n) return null;
        var result = new int[n];
        for (int i = 0; i < n; i++)
            if (r.NextInt() is { } v) result[i] = v; else return null;
        return result;
    }

    /// <summary>An ASCII faceList: "N (" then one "k(v1 ... vk)" per face.</summary>
    public static int[][]? ParseFaces(string text) => ParseFaces(new StringReader(text));

    /// <inheritdoc cref="ParseFaces(string)"/>
    public static int[][]? ParseFaces(TextReader text)
    {
        var r = new FoamListReader(text);
        if (r.ListCount() is not { } n) return null;
        var result = new int[n][];
        var face = new List<int>(8);
        for (int f = 0; f < n; f++)
            if (r.NextFace(face)) result[f] = [.. face]; else return null;
        return result;
    }

    /// <summary>An ASCII pointField: "N (" then one "(x y z)" per point.</summary>
    public static (double X, double Y, double Z)[]? ParsePoints(string text) => ParsePoints(new StringReader(text));

    /// <inheritdoc cref="ParsePoints(string)"/>
    public static (double X, double Y, double Z)[]? ParsePoints(TextReader text)
    {
        var r = new FoamListReader(text);
        if (r.ListCount() is not { } n) return null;
        var result = new (double, double, double)[n];
        for (int p = 0; p < n; p++)
        {
            if (r.NextNumber() is not { } x || r.NextNumber() is not { } y || r.NextNumber() is not { } z) return null;
            result[p] = (x, y, z);
        }
        return result;
    }

    /// <summary>
    /// A forward reader over an OpenFOAM ASCII list file, in 64 K chunks, so a file longer than a string streams through.
    /// The list starts at the first integer followed by '(' after the FoamFile header and any comments.
    /// </summary>
    private sealed class FoamListReader(TextReader reader)
    {
        private readonly char[] buffer = new char[1 << 16];
        private readonly char[] token = new char[64];
        private int length, position;

        private int Peek()
        {
            if (position < length) return buffer[position];
            length = reader.Read(buffer, 0, buffer.Length);
            position = 0;
            return length > 0 ? buffer[0] : -1;
        }

        private static bool Separator(int c) => c < 0 || char.IsWhiteSpace((char)c) || c is '(' or ')' or '{' or '}' or ';';

        /// <summary>Skips white space, // line and /* block */ comments; returns the next character, or -1 at the end.</summary>
        private int SkipBlank()
        {
            while (true)
            {
                int c = Peek();
                if (c < 0) return c;
                if (char.IsWhiteSpace((char)c)) { position++; continue; }
                if (c != '/') return c;
                position++;
                int next = Peek();
                if (next == '/') { while (Peek() is >= 0 and not '\n') position++; }
                else if (next == '*')
                {
                    position++;
                    for (int prev = 0, ch; (ch = Peek()) >= 0; prev = ch) { position++; if (prev == '*' && ch == '/') break; }
                }
            }
        }

        /// <summary>The token at the cursor (up to a separator): its length, or -1 when longer than a number can be.</summary>
        private int Token()
        {
            int n = 0;
            for (int c = Peek(); !Separator(c); c = Peek())
            {
                if (n < token.Length) token[n] = (char)c;
                n++;
                position++;
            }
            return n <= token.Length ? n : -1;
        }

        public int? ListCount()
        {
            while (true)
            {
                int c = SkipBlank();
                if (c < 0) return null;
                if (Separator(c)) { position++; continue; }
                int n = Token();
                var word = n > 0 ? token.AsSpan(0, n) : default;
                if (word.SequenceEqual("FoamFile")) { while (Peek() is >= 0 and not '}') position++; continue; }
                if (n > 0 && int.TryParse(word, NumberStyles.None, CultureInfo.InvariantCulture, out int count) && SkipBlank() == '(')
                {
                    position++;
                    return count;
                }
            }
        }

        /// <summary>The next number, skipping white space and parentheses; null at the end or on a token that is not one.</summary>
        public double? NextNumber()
        {
            int n = NumberToken();
            return n > 0 && double.TryParse(token.AsSpan(0, n), NumberStyles.Float, CultureInfo.InvariantCulture, out double v) ? v : null;
        }

        public int? NextInt()
        {
            int n = NumberToken();
            return n > 0 && int.TryParse(token.AsSpan(0, n), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int v) ? v : null;
        }

        private int NumberToken()
        {
            for (int c = Peek(); c >= 0 && (c is '(' or ')' || char.IsWhiteSpace((char)c)); c = Peek()) position++;
            return Token();
        }

        /// <summary>One "k(v1 ... vk)": the labels between the next '(' and its ')' (k itself is skipped, as it always was).</summary>
        public bool NextFace(List<int> face)
        {
            face.Clear();
            for (int c = Peek(); c != '('; c = Peek()) { if (c < 0) return false; position++; }
            position++;
            while (true)
            {
                int c = Peek();
                if (c < 0) return false;
                if (char.IsWhiteSpace((char)c)) { position++; continue; }
                if (c == ')') { position++; return true; }
                int n = Token();
                if (n <= 0 || !int.TryParse(token.AsSpan(0, n), NumberStyles.None, CultureInfo.InvariantCulture, out int v)) return false;
                face.Add(v);
            }
        }
    }

    /// <summary>
    /// The depth of a one-cell-deep 2D mesh: the extent of the points along the normal of its first <c>empty</c> patch face.
    /// Null for a 3D mesh (no empty patch) or an empty patch that cannot be read.
    /// </summary>
    private static double? EmptyDepth(string boundaryText, int[][] faces, (double X, double Y, double Z)[] points)
    {
        var empty = Regex.Match(boundaryText, @"\n\s*(\w+)\s*\n\s*\{[^}]*\btype\s+empty\s*;", RegexOptions.CultureInvariant);
        if (!empty.Success || PatchRange(boundaryText, empty.Groups[1].Value) is not { Count: > 0 } range || range.Start >= faces.Length) return null;
        int[] f = faces[range.Start];
        var c = Centroid(f, points);
        double nx = 0, ny = 0, nz = 0;
        for (int k = 0; k < f.Length; k++)
        {
            var p = points[f[k]];
            var q = points[f[(k + 1) % f.Length]];
            nx += (p.Y - c.Y) * (q.Z - c.Z) - (p.Z - c.Z) * (q.Y - c.Y);
            ny += (p.Z - c.Z) * (q.X - c.X) - (p.X - c.X) * (q.Z - c.Z);
            nz += (p.X - c.X) * (q.Y - c.Y) - (p.Y - c.Y) * (q.X - c.X);
        }
        Func<(double X, double Y, double Z), double> axis = Math.Abs(nx) >= Math.Abs(ny) && Math.Abs(nx) >= Math.Abs(nz) ? p => p.X
            : Math.Abs(ny) >= Math.Abs(nz) ? p => p.Y : p => p.Z;
        double depth = points.Max(axis) - points.Min(axis);
        return depth > 0 && double.IsFinite(depth) ? depth : null;
    }

    /// <summary>startFace and nFaces of <paramref name="patch"/> in an ASCII boundary file.</summary>
    public static (int Start, int Count)? PatchRange(string boundaryText, string patch)
    {
        var head = new Regex(@"\n\s*" + Regex.Escape(patch) + @"\s*\n\s*\{([^}]*)\}", RegexOptions.CultureInvariant).Match(boundaryText);
        if (!head.Success) return null;
        var nFaces = Regex.Match(head.Groups[1].Value, @"nFaces\s+(\d+)");
        var startFace = Regex.Match(head.Groups[1].Value, @"startFace\s+(\d+)");
        if (!nFaces.Success || !startFace.Success) return null;
        return (int.Parse(startFace.Groups[1].Value, CultureInfo.InvariantCulture), int.Parse(nFaces.Groups[1].Value, CultureInfo.InvariantCulture));
    }

    private static readonly Regex InternalList = new(@"nonuniform\s+List<scalar>\s*(\d+)\s*\(", RegexOptions.CultureInvariant);

    /// <summary>Reads <paramref name="count"/> numbers from <paramref name="start"/>, skipping parentheses and whitespace.</summary>
    private static double[]? ReadNumbers(string text, int start, int count)
    {
        var values = new double[count];
        int i = start, k = 0;
        while (k < count && i < text.Length)
        {
            char ch = text[i];
            if (ch == '(' || ch == ')' || char.IsWhiteSpace(ch)) { i++; continue; }
            int j = i;
            while (j < text.Length && !char.IsWhiteSpace(text[j]) && text[j] != '(' && text[j] != ')') j++;
            if (!double.TryParse(text.AsSpan(i, j - i), NumberStyles.Float, CultureInfo.InvariantCulture, out double v)) return null;
            values[k++] = v;
            i = j;
        }
        return k == count ? values : null;
    }

    private static bool Disjoint(int[] a, int[] b)
    {
        foreach (int x in a) foreach (int y in b) if (x == y) return false;
        return true;
    }

    private static (double X, double Y, double Z) Centroid(int[] face, (double X, double Y, double Z)[] points)
    {
        double x = 0, y = 0, z = 0;
        foreach (int v in face) { x += points[v].X; y += points[v].Y; z += points[v].Z; }
        return (x / face.Length, y / face.Length, z / face.Length);
    }

    private static double Area(int[] face, (double X, double Y, double Z)[] points)
    {
        var c = Centroid(face, points);
        double ax = 0, ay = 0, az = 0;
        for (int k = 0; k < face.Length; k++)
        {
            var p = points[face[k]];
            var q = points[face[(k + 1) % face.Length]];
            double ux = p.X - c.X, uy = p.Y - c.Y, uz = p.Z - c.Z;
            double wx = q.X - c.X, wy = q.Y - c.Y, wz = q.Z - c.Z;
            ax += uy * wz - uz * wy; ay += uz * wx - ux * wz; az += ux * wy - uy * wx;
        }
        return 0.5 * Math.Sqrt(ax * ax + ay * ay + az * az);
    }

    private static double Percentile(List<double> sorted, double q) =>
        sorted[Math.Clamp((int)Math.Ceiling(q * sorted.Count) - 1, 0, sorted.Count - 1)];
}
