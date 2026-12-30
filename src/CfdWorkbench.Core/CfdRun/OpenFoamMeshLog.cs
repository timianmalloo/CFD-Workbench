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
    (double MinX, double MinY, double MinZ, double MaxX, double MaxY, double MaxZ)? WingBounds,
    double MinFaceWeight = double.NaN,
    IReadOnlyList<string>? FailedCheckNames = null);

/// <summary>
/// Pure parsers for the OpenFOAM logs and fields the mesh step reads (plan next-waves C row item 2, G1). Every parser
/// fails closed: a quantity that is not in the text is reported as missing, never as a plausible default.
/// </summary>
public static class OpenFoamMeshLog
{
    private const string Num = @"([-+]?(?:\d+\.?\d*|\.\d+)(?:[eE][-+]?\d+)?)";
    private static readonly Regex Cells = new(@"^\s*cells:\s+(\d+)", RegexOptions.Multiline | RegexOptions.CultureInvariant);
    private static readonly Regex MinVolume = new(@"(?:Min volume = |Minimum negative volume: )" + Num, RegexOptions.CultureInvariant);
    private static readonly Regex NonOrtho = new(@"non-orthogonality Max: " + Num, RegexOptions.CultureInvariant);
    private static readonly Regex Skew = new(@"Max skewness = " + Num, RegexOptions.CultureInvariant);
    private static readonly Regex Determinant = new(@"Cell determinant \(wellposedness\) : minimum: " + Num, RegexOptions.CultureInvariant);
    private static readonly Regex Failed = new(@"^Failed (\d+) mesh checks\.", RegexOptions.Multiline | RegexOptions.CultureInvariant);
    private static readonly Regex Ok = new(@"^Mesh OK\.", RegexOptions.Multiline | RegexOptions.CultureInvariant);
    // v2512 gives no count in the failure line (primitiveMeshCheck.C:282), only in the line after it that names the set (checkGeometry.C:662).
    private static readonly Regex ZeroAreaLine = new(@"\*\*\*Zero or negative face area", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex ZeroAreaCount = new(@"<<Writing (\d+) zero area faces to set", RegexOptions.CultureInvariant);
    private static readonly Regex ZeroAreaSet = new(@"zero area faces to set", RegexOptions.CultureInvariant);
    private static readonly Regex OpenCellsRe = new(@"\*\*\*Open cells found, (?:max cell openness: [^,]*, )?number of (?:cells:|open cells) (\d+)[ \t\r]*$", RegexOptions.Multiline | RegexOptions.CultureInvariant);
    private static readonly Regex OpenCellsLine = new(@"\*\*\*Open cells", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex OpenCellsSet = new(@"<<Writing \S+ non closed cells to set", RegexOptions.CultureInvariant);
    private static readonly Regex ErrorFaces = new(@"\*\*\*Error in face pyramids: (\d+) faces", RegexOptions.CultureInvariant);
    private static readonly Regex ErrorFacesLine = new(@"\*\*\*Error in face pyramids", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex Box = new(@"\(" + Num + " " + Num + " " + Num + @"\) \(" + Num + " " + Num + " " + Num + @"\)", RegexOptions.CultureInvariant);
    private static readonly Regex FaceWeight = new(@"Face interpolation weight : minimum: " + Num, RegexOptions.CultureInvariant);
    private static readonly Regex FailedCheck = new(@"^\s*\*\*\*([^\n]*?)(?: found| detected|[,:]| \(-?\d|\.?[ \t\r]*$)[^\n]*$", RegexOptions.Multiline | RegexOptions.CultureInvariant);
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
        if (f.Success) failed = Count(f.Groups[1].Value, "failed checks");
        else if (Ok.IsMatch(log)) failed = 0;
        else throw new ContractError("CFD-CHECKMESH-UNREADABLE", "checkMesh log has no verdict line (Mesh OK. / Failed N mesh checks.).");

        var cellsMatch = Cells.Match(log);
        long cells = !cellsMatch.Success ? -1
            : long.TryParse(cellsMatch.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out long n) ? n : throw Unreadable("cells");
        int zero = CountFound(log, ZeroAreaLine, ZeroAreaCount, "Zero or negative face area");
        if (zero == 0 && ZeroAreaSet.IsMatch(log)) throw Unreadable("Zero or negative face area");
        int open = CountFound(log, OpenCellsLine, OpenCellsRe, "Open cells");
        if (open == 0 && OpenCellsSet.IsMatch(log)) throw Unreadable("Open cells");
        int invalid = CountFound(log, ErrorFacesLine, ErrorFaces, "Error in face pyramids");

        var domain = BoxAfter(log, "Overall domain bounding box")
            ?? throw new ContractError("CFD-CHECKMESH-UNREADABLE", "checkMesh log has no domain bounding box.");
        var wing = PatchBox(log, "wing");
        double weight = FaceWeight.Match(log) is { Success: true } fw ? D(fw.Groups[1].Value) : double.NaN;
        // The failed checks by name ("***Concave cells (using face planes) found, ..." -> "Concave cells (using face planes)", "***Error in face
        // tets: 32 faces ..." -> "Error in face tets"). A line with no known end of its name is its own name: a failed check always has one.
        string[] names = [.. FailedCheck.Matches(log).Select(m => m.Groups[1].Value.Trim()).Distinct(StringComparer.Ordinal)];
        return new CheckMeshSummary(cells, minVol, nonOrtho, skew, det, failed, zero, open, invalid, domain, wing, weight, names);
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
    /// The area of <paramref name="patch"/> of a polyMesh read by <see cref="PolyMeshProbe"/> (one parser for the probe and this):
    /// the sum of the face areas (fan triangulation about each face centre). Null when the patch is absent or out of range.
    /// </summary>
    public static double? PatchArea(PolyMeshData mesh, string patch = "wing")
    {
        ArgumentNullException.ThrowIfNull(mesh);
        if (PolyMeshProbe.PatchRange(mesh.Boundary, patch) is not var (start, nFaces) || start < 0 || start + nFaces > mesh.Faces.Length) return null;
        var points = mesh.Points;
        double area = 0;
        for (int index = start; index < start + nFaces; index++)
        {
            int[] face = mesh.Faces[index];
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
        return area;
    }

    /// <summary>
    /// The count of a check that writes its line only where it found some: 0 without such a line. Each line that is there must be read and be
    /// over 0; one that is not is refused, never "none". With more than one line the largest count stands.
    /// </summary>
    private static int CountFound(string log, Regex line, Regex count, string what)
    {
        int lines = line.Count(log);
        if (lines == 0) return 0;
        int[] counts = [.. count.Matches(log).Select(m => Count(m.Groups[1].Value, what))];
        return counts.Length == lines && counts.All(c => c > 0) ? counts.Max() : throw Unreadable(what);
    }

    private static int Count(string digits, string what) =>
        int.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out int count) ? count : throw Unreadable(what);

    private static ContractError Unreadable(string what) => new("CFD-CHECKMESH-UNREADABLE", $"checkMesh log has a '{what}' line whose count cannot be read.");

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
