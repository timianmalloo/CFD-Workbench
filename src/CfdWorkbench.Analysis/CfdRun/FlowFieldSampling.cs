using System.Globalization;
using System.Text;
using CfdWorkbench.Core;

namespace CfdWorkbench.Analysis.CfdRun;

/// <summary>
/// How a converged 3D wing run's velocity sample ended (Ruling 334): the time it was taken at, how long it took, and, when it failed,
/// the typed code and the reason in words, which always name the velocity sampling. A failure changes nothing in the run's record.
/// </summary>
public sealed record CfdFlowSample(string? TimeName, long DurationMs, long? PeakRssBytes, string? FailureCode = null, string? Failure = null)
{
    public bool Succeeded => Failure is null;
}

/// <summary>
/// The solved velocity near the wing, sampled for the Studio's streamlines and tip-vortex core (Ruling 333 D5, Ruling 334). The Studio
/// does not read the solver's 3D mesh: after a converged run, OpenFOAM interpolates U (cellPoint) at the points of two uniform boxes,
/// and the flow bundle is traced from that (<c>FlowVelocityField</c>). The two boxes are set from the wing's own wall sample at the
/// latest time (<c>postProcessing/wingSurface/&lt;time&gt;/*.raw</c>), so no geometry is assumed:
/// <list type="bullet">
/// <item><c>near</c> covers the wing and its wake for the streamlines: from half a root chord ahead of the wing to two half spans behind
/// it, from the symmetry plane to 1.25 half spans, and two root chords high; spacing root chord / 16.</item>
/// <item><c>tip</c> covers the tip vortex: from a quarter tip chord ahead of the tip's trailing edge to three tip chords behind it, from
/// one tip chord inboard of the tip to half a tip chord outboard, one tip chord high; spacing tip chord / 40.</item>
/// </list>
/// Each box is capped at <see cref="MaxPoints"/> points (the spacing grows if needed). The sample is written to
/// <c>postProcessing/flowField/&lt;time&gt;/near_U.xy</c> and <c>tip_U.xy</c> (raw <c>x y z Ux Uy Uz</c>); it is reduced into the flow
/// bundle and then counts as a heavy directory for retention (D6), never copied into the run's <c>flow</c> folder.
/// </summary>
public static class FlowFieldSampling
{
    /// <summary>The function object's name, and so the folder under <c>postProcessing</c> the sample is written to.</summary>
    public const string SampleObject = "flowField";

    /// <summary>The sampling dictionary the post-solve step passes to the solver's function-object-only mode.</summary>
    public const string DictPath = "system/flowFieldSample";

    public const int MaxPoints = 400_000;

    public const string FailedCode = "CFD-FLOW-SAMPLE-FAILED";

    /// <summary>
    /// The step's time limit. simplify: one fixed bound, about four times the 14.1 min measured alone on run 8c31ebd5 (5.7 M cells,
    /// docs/proof/flow-sampling-measure); raise it, or scale it with the cell count, if a larger mesh's sampling is stopped by it.
    /// </summary>
    public static readonly TimeSpan Timeout = TimeSpan.FromHours(1);

    /// <summary>
    /// Writes <see cref="DictPath"/> into the case from its latest wall sample and returns that time's name; refuses
    /// (<see cref="FailedCode"/>) when the case has no wall sample or the sample cannot set the boxes.
    /// </summary>
    public static string WriteDictionary(string caseDirectory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(caseDirectory);
        var (time, file) = LatestWallSample(caseDirectory)
            ?? throw new ContractError(FailedCode, "The velocity sampling found no wing surface sample to place its boxes.");
        string text = Dictionary(Boxes(WingPoints(file)));
        string path = Path.Combine(caseDirectory, DictPath.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text, new UTF8Encoding(false));
        return time;
    }

    /// <summary>
    /// The step's outcome from the substrate's result and the files it left: a stop, a non-zero exit or a missing box file is a
    /// failure that names the velocity sampling.
    /// </summary>
    public static CfdFlowSample Judge(string caseDirectory, string timeName, SubstrateProcessResult step)
    {
        ArgumentNullException.ThrowIfNull(step);
        string? failure = step.Cancelled ? "The velocity sampling was stopped before it finished."
            : step.TimedOut ? string.Create(CultureInfo.InvariantCulture, $"The velocity sampling was stopped at its time limit after {step.DurationMs / 60000.0:0} min.")
            : step.ExitCode != 0 ? string.Create(CultureInfo.InvariantCulture, $"The velocity sampling exited with code {step.ExitCode}.")
            : !HasSample(caseDirectory, timeName) ? $"The velocity sampling wrote no sample at time {timeName}."
            : null;
        return new CfdFlowSample(timeName, step.DurationMs, step.PeakRssBytes, failure is null ? null : FailedCode, failure);
    }

    /// <summary>True when every box of the sample exists at <paramref name="timeName"/> and holds rows.</summary>
    public static bool HasSample(string caseDirectory, string timeName)
    {
        string dir = Path.Combine(caseDirectory, "postProcessing", SampleObject, timeName);
        return BoxNames.All(name => new FileInfo(Path.Combine(dir, name + "_U.xy")) is { Exists: true, Length: > 0 });
    }

    private static readonly string[] BoxNames = ["near", "tip"];

    /// <summary>The first raw file (by name) of the latest <c>wingSurface</c> time, as the extractor reads the same wall sample.</summary>
    private static (string Time, string File)? LatestWallSample(string caseDirectory)
    {
        string root = Path.Combine(caseDirectory, "postProcessing", "wingSurface");
        if (!Directory.Exists(root)) return null;
        (double T, string Time, string File)? best = null;
        foreach (string dir in Directory.EnumerateDirectories(root))
        {
            string name = Path.GetFileName(dir);
            if (!double.TryParse(name, NumberStyles.Float, CultureInfo.InvariantCulture, out double t) || !double.IsFinite(t)) continue;
            string? first = Directory.GetFiles(dir, "*.raw").Order(StringComparer.Ordinal).FirstOrDefault();
            if (first is not null && (best is null || t > best.Value.T)) best = (t, name, first);
        }
        return best is { } b ? (b.Time, b.File) : null;
    }

    private static List<(double X, double Y, double Z)> WingPoints(string file)
    {
        var points = new List<(double, double, double)>();
        using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
        using var reader = new StreamReader(stream);
        while (reader.ReadLine() is { } line)
        {
            if (line.StartsWith('#') || string.IsNullOrWhiteSpace(line)) continue;
            var parts = line.Split((char[]?)null, 4, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 3) throw new ContractError(FailedCode, "The velocity sampling could not read the wing surface sample.");
            var p = new double[3];
            for (int i = 0; i < 3; i++)
                if (!double.TryParse(parts[i], NumberStyles.Float, CultureInfo.InvariantCulture, out p[i]) || !double.IsFinite(p[i]))
                    throw new ContractError(FailedCode, "The velocity sampling could not read the wing surface sample.");
            points.Add((p[0], p[1], p[2]));
        }
        if (points.Count == 0) throw new ContractError(FailedCode, "The velocity sampling found a wing surface sample with no rows.");
        return points;
    }

    /// <summary>One box: its origin, span and points per axis (an <c>array</c> set spaces n points at span / (n + 1)).</summary>
    internal sealed record Box(string Name, (double X, double Y, double Z) Origin, (double X, double Y, double Z) Span, (int X, int Y, int Z) Points);

    internal static IReadOnlyList<Box> Boxes(IReadOnlyList<(double X, double Y, double Z)> points)
    {
        double s = points.Max(p => Math.Abs(p.Y));
        var root = points.Where(p => Math.Abs(p.Y) <= 0.05 * s).Select(p => p.X).ToList();
        var tip = points.Where(p => Math.Abs(p.Y) >= 0.95 * s).Select(p => p.X).ToList();
        if (!(s > 0) || root.Count == 0 || tip.Count == 0)
            throw new ContractError(FailedCode, "The velocity sampling could not find the wing's root and tip in its surface sample.");
        double cRoot = root.Max() - root.Min(), cTip = tip.Max() - tip.Min();
        if (!(cRoot > 0) || !(cTip > 0))
            throw new ContractError(FailedCode, "The velocity sampling could not measure the wing's root and tip chords in its surface sample.");
        double zMid = points.Average(p => p.Z), xMin = points.Min(p => p.X), xMax = points.Max(p => p.X), tipTe = tip.Max();
        return
        [
            Fit("near", (xMin - 0.5 * cRoot, 0.0, zMid - 0.75 * cRoot), (xMax - xMin + 0.5 * cRoot + 2.0 * s, 1.25 * s, 2.0 * cRoot), cRoot / 16),
            Fit("tip", (tipTe - 0.25 * cTip, s - cTip, zMid - 0.4 * cTip), (3.25 * cTip, 1.5 * cTip, cTip), cTip / 40)
        ];
    }

    private static Box Fit(string name, (double X, double Y, double Z) origin, (double X, double Y, double Z) span, double spacing)
    {
        while (true)
        {
            int Count(double length) => Math.Max(2, (int)Math.Round(length / spacing) - 1);
            var n = (Count(span.X), Count(span.Y), Count(span.Z));
            if ((long)n.Item1 * n.Item2 * n.Item3 <= MaxPoints) return new Box(name, origin, span, n);
            spacing *= 1.1;
        }
    }

    /// <summary>The <c>sets</c> function object, one <c>array</c> set per box, raw format, cellPoint interpolation, U only.</summary>
    internal static string Dictionary(IReadOnlyList<Box> boxes)
    {
        static string V(double x, double y, double z) =>
            string.Create(CultureInfo.InvariantCulture, $"({x:G9} {y:G9} {z:G9})");
        var text = new StringBuilder()
            .Append("FoamFile\n{\n    version 2.0;\n    format ascii;\n    class dictionary;\n    object flowFieldSample;\n}\n\n")
            .Append("functions\n{\n    ").Append(SampleObject).Append("\n    {\n        type sets;\n        libs (sampling);\n        writeControl writeTime;\n")
            .Append("        setFormat raw;\n        interpolationScheme cellPoint;\n        fields (U);\n        sets\n        {\n");
        foreach (var b in boxes)
        {
            text.Append("            ").Append(b.Name).Append("\n            {\n                type array;\n                axis xyz;\n")
                .Append(string.Create(CultureInfo.InvariantCulture, $"                pointsDensity ({b.Points.X} {b.Points.Y} {b.Points.Z});\n"))
                .Append("                spanBox ").Append(V(b.Span.X, b.Span.Y, b.Span.Z)).Append(";\n")
                .Append("                origin ").Append(V(b.Origin.X, b.Origin.Y, b.Origin.Z)).Append(";\n")
                .Append("                rotation { type axes; e1 (1 0 0); e2 (0 1 0); }\n            }\n");
        }
        return text.Append("        }\n    }\n}\n").ToString();
    }
}
