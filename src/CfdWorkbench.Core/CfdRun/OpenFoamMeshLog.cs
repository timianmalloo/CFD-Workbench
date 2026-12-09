using System.Globalization;
using System.Text.RegularExpressions;

namespace CfdWorkbench.Core.CfdRun;

/// <summary>What <c>checkMesh -allGeometry -allTopology</c> (OpenFOAM ESI v2512) reports, as read from its log.</summary>
public sealed record CheckMeshSummary(
    long Cells,
    double MinCellVolume,
    double MaxNonOrthogonalityDeg,
    double MaxSkewness,
    double MinCellDeterminant,
    int FailedChecks,
    int ZeroAreaFaces,
    int OpenCells,
    int InvalidFaces,
    (double MinX, double MinY, double MinZ, double MaxX, double MaxY, double MaxZ) DomainBounds,
    (double MinX, double MinY, double MinZ, double MaxX, double MaxY, double MaxZ)? WingBounds);

/// <summary>Per-face prism layer counts on the wing patch, from snappyHexMesh's <c>nSurfaceLayers</c> field.</summary>
public sealed record LayerCoverage(int Faces, double AtLeast20Fraction, double AtLeast10Fraction, double MeanLayers);

/// <summary>
/// Pure parsers for the OpenFOAM logs and fields the mesh step reads (plan next-waves C row item 2, G1). Every parser
/// fails closed: a quantity that is not in the text is reported as missing, never as a plausible default.
/// </summary>
public static class OpenFoamMeshLog
{
    private const string Num = @"([-+]?(?:\d+\.?\d*|\.\d+)(?:[eE][-+]?\d+)?)";
    private static readonly Regex Cells = new(@"^\s*cells:\s+(\d+)", RegexOptions.Multiline | RegexOptions.CultureInvariant);
    private static readonly Regex MinVolume = new(@"Min volume = " + Num, RegexOptions.CultureInvariant);
    private static readonly Regex NonOrtho = new(@"non-orthogonality Max: " + Num, RegexOptions.CultureInvariant);
    private static readonly Regex Skew = new(@"Max skewness = " + Num, RegexOptions.CultureInvariant);
    private static readonly Regex Determinant = new(@"Cell determinant \(wellposedness\) : minimum: " + Num, RegexOptions.CultureInvariant);
    private static readonly Regex Failed = new(@"^Failed (\d+) mesh checks\.", RegexOptions.Multiline | RegexOptions.CultureInvariant);
    private static readonly Regex Ok = new(@"^Mesh OK\.", RegexOptions.Multiline | RegexOptions.CultureInvariant);
    private static readonly Regex ZeroArea = new(@"\*\*\*Zero or negative face area detected\.\s+Minimum area: [^\n]*?(?:number of faces: (\d+))?", RegexOptions.CultureInvariant);
    private static readonly Regex OpenCellsRe = new(@"\*\*\*Open cells found, (?:max cell openness: [^,]*, )?number of cells: (\d+)", RegexOptions.CultureInvariant);
    private static readonly Regex ErrorFaces = new(@"\*\*\*Error in face pyramids: (\d+) faces", RegexOptions.CultureInvariant);
    private static readonly Regex Box = new(@"\(" + Num + " " + Num + " " + Num + @"\) \(" + Num + " " + Num + " " + Num + @"\)", RegexOptions.CultureInvariant);
    private static readonly Regex Rss = new(@"Maximum resident set size \(kbytes\):\s*(\d+)", RegexOptions.CultureInvariant);

    /// <summary>Parses a checkMesh log. Refuses (CFD-CHECKMESH-UNREADABLE) a log without its geometry block or verdict.</summary>
    public static CheckMeshSummary ParseCheckMesh(string log)
    {
        ArgumentNullException.ThrowIfNull(log);
        double minVol = Required(MinVolume, log, "Min volume");
        double nonOrtho = Required(NonOrtho, log, "non-orthogonality");
        double skew = Required(Skew, log, "Max skewness");
        double det = Required(Determinant, log, "Cell determinant (run checkMesh with -allGeometry)");
        int failed;
        var f = Failed.Match(log);
        if (f.Success) failed = int.Parse(f.Groups[1].Value, CultureInfo.InvariantCulture);
        else if (Ok.IsMatch(log)) failed = 0;
        else throw new ContractError("CFD-CHECKMESH-UNREADABLE", "checkMesh log has no verdict line (Mesh OK. / Failed N mesh checks.).");

        var cellsMatch = Cells.Match(log);
        long cells = cellsMatch.Success ? long.Parse(cellsMatch.Groups[1].Value, CultureInfo.InvariantCulture) : -1;
        int zero = ZeroArea.Match(log) is { Success: true } z ? (z.Groups[1].Success ? int.Parse(z.Groups[1].Value, CultureInfo.InvariantCulture) : 1) : 0;
        int open = OpenCellsRe.Match(log) is { Success: true } o ? int.Parse(o.Groups[1].Value, CultureInfo.InvariantCulture) : 0;
        int invalid = ErrorFaces.Match(log) is { Success: true } e ? int.Parse(e.Groups[1].Value, CultureInfo.InvariantCulture) : 0;

        var domain = BoxAfter(log, "Overall domain bounding box")
            ?? throw new ContractError("CFD-CHECKMESH-UNREADABLE", "checkMesh log has no domain bounding box.");
        var wing = PatchBox(log, "wing");
        return new CheckMeshSummary(cells, minVol, nonOrtho, skew, det, failed, zero, open, invalid, domain, wing);
    }

    /// <summary>
    /// Layer coverage on <paramref name="patch"/> from an ASCII <c>nSurfaceLayers</c> volScalarField written by
    /// snappyHexMesh (<c>writeFlags (layerFields)</c>). Null when the patch carries no per-face list.
    /// </summary>
    public static LayerCoverage? ParseLayerField(string fieldText, string patch = "wing")
    {
        ArgumentNullException.ThrowIfNull(fieldText);
        int bf = fieldText.IndexOf("boundaryField", StringComparison.Ordinal);
        if (bf < 0) return null;
        var head = new Regex(@"\n\s*" + Regex.Escape(patch) + @"\s*\n\s*\{", RegexOptions.CultureInvariant).Match(fieldText, bf);
        if (!head.Success) return null;
        int close = fieldText.IndexOf('}', head.Index + head.Length);
        string block = fieldText[head.Index..(close < 0 ? fieldText.Length : close)];
        var uniform = Regex.Match(block, @"value\s+uniform\s+" + Num, RegexOptions.CultureInvariant);
        if (uniform.Success) return null;
        var list = Regex.Match(block, @"List<scalar>\s*(\d+)\s*\(([^)]*)\)", RegexOptions.CultureInvariant | RegexOptions.Singleline);
        if (!list.Success) return null;
        int n = int.Parse(list.Groups[1].Value, CultureInfo.InvariantCulture);
        var values = list.Groups[2].Value.Split((char[])[' ', '\n', '\r', '\t'], StringSplitOptions.RemoveEmptyEntries)
            .Select(v => double.Parse(v, NumberStyles.Float, CultureInfo.InvariantCulture)).ToArray();
        if (n == 0 || values.Length != n) return null;
        return new LayerCoverage(n, values.Count(v => v >= 20.0) / (double)n, values.Count(v => v >= 10.0) / (double)n, values.Average());
    }

    /// <summary>GNU time's <c>Maximum resident set size</c> in bytes, or null when the line is absent (never 0).</summary>
    public static long? ParsePeakRssBytes(string? timeOutput)
    {
        if (string.IsNullOrEmpty(timeOutput)) return null;
        var matches = Rss.Matches(timeOutput);
        if (matches.Count == 0) return null;
        long kb = matches.Max(m => long.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture));
        return kb > 0 ? kb * 1024L : null;
    }

    /// <summary>
    /// The area of <paramref name="patch"/> from an ASCII polyMesh (<c>boundary</c>, <c>faces</c>, <c>points</c>):
    /// the sum of the face areas (fan triangulation about each face centre). Null when the patch is absent.
    /// </summary>
    public static double? PatchArea(string boundaryText, string facesText, string pointsText, string patch = "wing")
    {
        var head = new Regex(@"\n\s*" + Regex.Escape(patch) + @"\s*\n\s*\{([^}]*)\}", RegexOptions.CultureInvariant).Match(boundaryText);
        if (!head.Success) return null;
        int nFaces = int.Parse(Regex.Match(head.Groups[1].Value, @"nFaces\s+(\d+)").Groups[1].Value, CultureInfo.InvariantCulture);
        int start = int.Parse(Regex.Match(head.Groups[1].Value, @"startFace\s+(\d+)").Groups[1].Value, CultureInfo.InvariantCulture);
        var points = ReadPoints(pointsText);
        double area = 0;
        int index = 0;
        foreach (var face in ReadFaces(facesText))
        {
            if (index >= start + nFaces) break;
            if (index++ < start) continue;
            double cx = 0, cy = 0, cz = 0;
            foreach (int v in face) { cx += points[v].X; cy += points[v].Y; cz += points[v].Z; }
            cx /= face.Length; cy /= face.Length; cz /= face.Length;
            double ax = 0, ay = 0, az = 0;
            for (int k = 0; k < face.Length; k++)
            {
                var p = points[face[k]];
                var q = points[face[(k + 1) % face.Length]];
                double ux = p.X - cx, uy = p.Y - cy, uz = p.Z - cz;
                double wx = q.X - cx, wy = q.Y - cy, wz = q.Z - cz;
                ax += uy * wz - uz * wy; ay += uz * wx - ux * wz; az += ux * wy - uy * wx;
            }
            area += 0.5 * Math.Sqrt(ax * ax + ay * ay + az * az);
        }
        return index >= start + nFaces ? area : null;
    }

    private static List<(double X, double Y, double Z)> ReadPoints(string text)
    {
        var list = new List<(double, double, double)>();
        foreach (Match m in new Regex(@"^\(" + Num + " " + Num + " " + Num + @"\)\s*$", RegexOptions.Multiline | RegexOptions.CultureInvariant).Matches(text))
            list.Add((D(m.Groups[1].Value), D(m.Groups[2].Value), D(m.Groups[3].Value)));
        return list;
    }

    private static IEnumerable<int[]> ReadFaces(string text)
    {
        foreach (Match m in new Regex(@"^\d+\(([\d ]+)\)\s*$", RegexOptions.Multiline | RegexOptions.CultureInvariant).Matches(text))
            yield return [.. m.Groups[1].Value.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(v => int.Parse(v, CultureInfo.InvariantCulture))];
    }

    private static double Required(Regex re, string log, string what)
    {
        var m = re.Match(log);
        if (!m.Success) throw new ContractError("CFD-CHECKMESH-UNREADABLE", $"checkMesh log has no '{what}' line.");
        return D(m.Groups[1].Value);
    }

    private static (double, double, double, double, double, double)? BoxAfter(string log, string label)
    {
        int at = log.IndexOf(label, StringComparison.Ordinal);
        if (at < 0) return null;
        int eol = log.IndexOf('\n', at);
        var m = Box.Match(log[at..(eol < 0 ? log.Length : eol)]);
        return m.Success ? ToBox(m) : null;
    }

    private static (double, double, double, double, double, double)? PatchBox(string log, string patch)
    {
        var m = new Regex(@"^\s+" + Regex.Escape(patch) + @"\s+\d+\s+\d+\s+[^\n(]*\([^)]*\)\s*" + Box, RegexOptions.Multiline | RegexOptions.CultureInvariant).Match(log);
        if (!m.Success) return null;
        var inner = Box.Match(m.Value);
        return inner.Success ? ToBox(inner) : null;
    }

    private static (double, double, double, double, double, double) ToBox(Match m) =>
        (D(m.Groups[1].Value), D(m.Groups[2].Value), D(m.Groups[3].Value), D(m.Groups[4].Value), D(m.Groups[5].Value), D(m.Groups[6].Value));

    private static double D(string s) => double.Parse(s, NumberStyles.Float, CultureInfo.InvariantCulture);
}
