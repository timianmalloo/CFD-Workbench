using System.Buffers.Text;
using System.Text;
using System.Text.RegularExpressions;
using CfdWorkbench.Core;

namespace CfdWorkbench.Azure;

/// <summary>
/// How large a mesh is. This computer knows it before a byte of the returned mesh is read. <paramref name="LargestFace"/> is the most corners of one face:
/// 4 for blocks, and more for the wing, whose tip closes with polygons (a stored run has faces of 34).
/// </summary>
public sealed record MeshCounts(long Points, long Faces, long InternalFaces, long Cells, int LargestFace);

/// <summary>
/// The exact size of the mesh that blockMesh makes of a <c>blockMeshDict</c>: each edge and each face that blocks share is counted once. It holds for
/// blocks that share whole faces, with no merged patches and no collapsed edge, as the section case has.
/// </summary>
public static partial class BlockMeshCounts
{
    public static MeshCounts Of(string dictionary)
    {
        var edges = new Dictionary<(int, int), long>();
        var faces = new Dictionary<(int, int, int, int), (long Cells, long Inner, int Blocks)>();
        var corners = new HashSet<int>();
        long cells = 0, inner = 0, within = 0;
        foreach (Match block in Block().Matches(dictionary))
        {
            int[] v = [.. block.Groups[1].Value.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(int.Parse)];
            long[] n = [.. block.Groups[2].Value.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(long.Parse)];
            if (v.Distinct().Count() != 8 || n.Any(k => k < 1)) throw new InvalidOperationException("A block of this mesh has a collapsed edge or no cells.");
            corners.UnionWith(v);
            cells += n[0] * n[1] * n[2];
            inner += (n[0] - 1) * (n[1] - 1) * (n[2] - 1);
            within += (n[0] - 1) * n[1] * n[2] + n[0] * (n[1] - 1) * n[2] + n[0] * n[1] * (n[2] - 1);
            foreach (var (a, b, axis) in Edges)
            {
                var key = (Math.Min(v[a], v[b]), Math.Max(v[a], v[b]));
                if (!edges.TryAdd(key, n[axis]) && edges[key] != n[axis]) throw new InvalidOperationException("Two blocks of this mesh divide one edge differently.");
            }
            foreach (var (corner, first, second) in Faces)
            {
                int[] q = [.. corner.Select(c => v[c]).Order()];
                var key = (q[0], q[1], q[2], q[3]);
                faces[key] = (n[first] * n[second], (n[first] - 1) * (n[second] - 1), faces.TryGetValue(key, out var seen) ? seen.Blocks + 1 : 1);
            }
        }
        if (cells == 0 || faces.Values.Any(f => f.Blocks > 2)) throw new InvalidOperationException("The blocks of this mesh could not be read.");
        return new MeshCounts(corners.Count + edges.Values.Sum(n => n - 1) + faces.Values.Sum(f => f.Inner) + inner,
            within + faces.Values.Sum(f => f.Cells), within + faces.Values.Where(f => f.Blocks == 2).Sum(f => f.Cells), cells, 4);
    }

    // The corners of a hex in the order of blockMesh; the last number is the direction (0, 1, 2) in which the edge runs.
    private static readonly (int, int, int)[] Edges = [(0, 1, 0), (3, 2, 0), (4, 5, 0), (7, 6, 0), (1, 2, 1), (0, 3, 1), (5, 6, 1), (4, 7, 1), (0, 4, 2), (1, 5, 2), (2, 6, 2), (3, 7, 2)];
    private static readonly (int[], int, int)[] Faces = [([0, 4, 7, 3], 1, 2), ([1, 2, 6, 5], 1, 2), ([0, 1, 5, 4], 0, 2), ([3, 7, 6, 2], 0, 2), ([0, 3, 2, 1], 0, 1), ([4, 5, 6, 7], 0, 1)];

    [GeneratedRegex(@"hex\s*\(\s*((?:\d+\s+){7}\d+)\s*\)\s*\(\s*(\d+\s+\d+\s+\d+)\s*\)", RegexOptions.CultureInvariant)] private static partial Regex Block();
}

/// <summary>
/// Looks through the five files of a returned mesh before any reader of the product opens them. The node is not trusted: each count in a header must be
/// the one that this computer expects, each index is checked against its range, and nothing is kept in memory, so no number in a file makes it large.
/// </summary>
public static partial class ReturnedMesh
{
    /// <summary>Throws <see cref="AzureCodes.BundleUnsafe"/> when a file is not whole or does not fit the expected mesh.</summary>
    /// <param name="open">Opens one of the files <c>points</c>, <c>faces</c>, <c>owner</c>, <c>neighbour</c>, <c>boundary</c>.</param>
    public static void Check(Func<string, Stream> open, MeshCounts expected, IReadOnlySet<string> patches, CancellationToken ct = default)
    {
        using (var points = new Reader(open("points"), ct))
        {
            points.Begin("vectorField", expected.Points);
            for (long i = 0; i < expected.Points; i++)
            {
                points.Sign('(');
                for (int axis = 0; axis < 3; axis++) if (!(Math.Abs(points.Real()) <= LargestCoordinate)) throw Unsafe();   // false for NaN too
                points.Sign(')');
            }
            points.End();
        }
        using (var faces = new Reader(open("faces"), ct))
        {
            faces.Begin("faceList", expected.Faces);
            long[] corner = new long[expected.LargestFace];
            for (long i = 0; i < expected.Faces; i++)
            {
                int corners = (int)faces.Whole(expected.LargestFace);
                if (corners < 3) throw Unsafe();
                faces.Sign('(');
                for (int c = 0; c < corners; c++)
                {
                    corner[c] = faces.Whole(expected.Points - 1);
                    if (corner.AsSpan(0, c).Contains(corner[c])) throw Unsafe();
                }
                faces.Sign(')');
            }
            faces.End();
        }
        // The two lists run beside each other: a neighbour is always a later cell than its owner.
        using (var owner = new Reader(open("owner"), ct))
        using (var neighbour = new Reader(open("neighbour"), ct))
        {
            owner.Begin("labelList", expected.Faces);
            neighbour.Begin("labelList", expected.InternalFaces);
            for (long i = 0; i < expected.Faces; i++)
            {
                long cell = owner.Whole(expected.Cells - 1);
                if (i < expected.InternalFaces && neighbour.Whole(expected.Cells - 1) <= cell) throw Unsafe();
            }
            owner.End();
            neighbour.End();
        }
        CheckBoundary(open("boundary"), expected, patches);
    }

    private const double LargestCoordinate = 1e5;
    private const int LargestBoundary = 1 << 16, LargestToken = 64, LargestHeader = 4096;

    private static ContractError Unsafe() => new(AzureCodes.BundleUnsafe, "A result file is damaged or not safe, so nothing was stored from it. The files stay in Azure.");

    /// <summary>The patches follow one another from the first outer face to the last, and each has a name that the case gave it.</summary>
    private static void CheckBoundary(Stream stream, MeshCounts expected, IReadOnlySet<string> patches)
    {
        string text;
        using (stream)
        {
            byte[] bytes = new byte[LargestBoundary + 1];
            int read = stream.ReadAtLeast(bytes, bytes.Length, throwOnEndOfStream: false);
            if (read > LargestBoundary || bytes.AsSpan(0, read).ContainsAnyExceptInRange((byte)'\t', (byte)'~')) throw Unsafe();
            text = Encoding.ASCII.GetString(bytes, 0, read);
        }
        if (Boundary().Match(text) is not { Success: true } whole || whole.Groups["count"].Value != patches.Count.ToString(System.Globalization.CultureInfo.InvariantCulture)) throw Unsafe();
        long next = expected.InternalFaces;
        var left = new HashSet<string>(patches, StringComparer.Ordinal);
        for (int i = 0; i < whole.Groups["name"].Captures.Count; i++)
        {
            if (!left.Remove(whole.Groups["name"].Captures[i].Value) || !long.TryParse(whole.Groups["faces"].Captures[i].ValueSpan, out long faces) || !long.TryParse(whole.Groups["start"].Captures[i].ValueSpan, out long start)
                || start != next || faces < 0 || faces > expected.Faces - next) throw Unsafe();
            next += faces;
        }
        if (left.Count > 0 || next != expected.Faces) throw Unsafe();
    }

    // NonBacktracking: the time to refuse a bent file grows with its length only.
    [GeneratedRegex(@"\A(?:/\*[^*]*(?:\*+[^*/][^*]*)*\*+/\s*)?FoamFile\s*\{[A-Za-z0-9_\s.;""/=:]*\}\s*(?://[^\n]*\n\s*)*(?<count>\d{1,3})\s*\(\s*"
        + @"(?:(?<name>[A-Za-z]{1,40})\s*\{\s*type\s+[A-Za-z]{1,40};\s*(?:inGroups\s+1\([A-Za-z]{1,40}\);\s*)?nFaces\s+(?<faces>\d{1,18});\s*startFace\s+(?<start>\d{1,18});\s*\}\s*)*\)\s*(?://[^\n]*\s*)*\z", RegexOptions.CultureInvariant, 2000)]
    private static partial Regex Boundary();

    /// <summary>One list of OpenFOAM, read token by token from a small buffer.</summary>
    private sealed class Reader(Stream stream, CancellationToken ct) : IDisposable
    {
        private readonly byte[] buffer = new byte[1 << 16], token = new byte[LargestToken];
        private int at, end;

        private int Peek()
        {
            if (at == end)
            {
                ct.ThrowIfCancellationRequested();
                (at, end) = (0, stream.Read(buffer));
                if (end == 0) return -1;
            }
            return buffer[at];
        }

        private int Take() { int b = Peek(); if (b >= 0) at++; return b; }

        /// <summary>The banner, a header of plain words with this class, and the count that is expected.</summary>
        public void Begin(string type, long count)
        {
            var header = new StringBuilder();
            while (Peek() is var b && b != '}')
            {
                if (b < 0 || header.Length > LargestHeader || b is not ('\n' or '\r' or '\t' or (>= ' ' and <= '~'))) throw Unsafe();
                header.Append((char)Take());
            }
            Take();
            string text = header.ToString();
            if (!Header().IsMatch(text) || !text.Contains(" " + type + ";", StringComparison.Ordinal) || !text.Contains(" ascii;", StringComparison.Ordinal)) throw Unsafe();
            if (Whole(long.MaxValue) != count) throw Unsafe();
            Sign('(');
        }

        public void Sign(char sign) { Skip(); if (Take() != sign) throw Unsafe(); }

        public void End() { Sign(')'); Skip(); if (Peek() >= 0) throw Unsafe(); }

        /// <summary>A whole number from 0 to <paramref name="most"/>.</summary>
        public long Whole(long most)
        {
            Skip();
            long value = 0;
            int digits = 0;
            for (; Peek() is >= '0' and <= '9'; digits++)
            {
                if (digits == 18) throw Unsafe();
                value = value * 10 + Take() - '0';
            }
            return digits > 0 && value <= most ? value : throw Unsafe();
        }

        public double Real()
        {
            Skip();
            int length = 0;
            while (Peek() is (>= '0' and <= '9') or '+' or '-' or '.' or 'e' or 'E')
            {
                if (length == LargestToken) throw Unsafe();
                token[length++] = (byte)Take();
            }
            return Utf8Parser.TryParse(token.AsSpan(0, length), out double value, out int used) && used == length && length > 0 ? value : throw Unsafe();
        }

        /// <summary>White space, and a line that starts with two strokes.</summary>
        private void Skip()
        {
            while (true)
            {
                while (Peek() is ' ' or '\n' or '\r' or '\t') at++;
                if (Peek() != '/') return;
                Take();
                if (Take() != '/') throw Unsafe();
                while (Peek() is not ('\n' or -1)) at++;
            }
        }

        public void Dispose() => stream.Dispose();
    }

    [GeneratedRegex(@"\A\s*(?:/\*[^*]*(?:\*+[^*/][^*]*)*\*+/\s*)?FoamFile\s*\{(?:\s*(?:version|format|class|arch|note|location|object)\s+(?:""[A-Za-z0-9_ .;:=/]*""|[A-Za-z0-9_.]+);)+\s*\z", RegexOptions.CultureInvariant, 2000)]
    private static partial Regex Header();
}
