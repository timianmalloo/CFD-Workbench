using System.Globalization;
using System.Text;
using CfdWorkbench.Core.CfdRun;

namespace CfdWorkbench.Analysis.CfdRun;

/// <summary>
/// What a run is doing now, reported at every state change and, while it solves, whenever the force file has grown.
/// <paramref name="CaseDirectory"/> is null until the case is staged; a live monitor reads the solver's own files there. The
/// coefficients are the last iteration's, not a window mean: nothing about a running solve is a result.
/// </summary>
public sealed record CfdRunProgress(
    string RunId,
    string RunKey,
    CfdRunState State,
    string? CaseDirectory,
    int MaxIterations,
    int? Iteration = null,
    double? Cl = null,
    double? Cd = null,
    string? Note = null,
    TimeSpan? SamplingElapsed = null)
{
    /// <summary>FR-171: the phase after the solver has ended and before the run's outcome, while the velocity is sampled.</summary>
    public const string SamplingPhase = "Solve complete · sampling velocity";

    /// <summary>True while the solved run's velocity is sampled (<see cref="SamplingElapsed"/> is how long that has taken).</summary>
    public bool Sampling => SamplingElapsed is not null;

    /// <summary>"Solve complete · sampling velocity · 1 min 05 s" while sampling; null otherwise. Both clients show this line.</summary>
    public string? SamplingText => SamplingElapsed is { } e
        ? string.Create(CultureInfo.InvariantCulture, $"{SamplingPhase} · {(int)e.TotalMinutes} min {e.Seconds:00} s")
        : null;
}

/// <summary>Reads the last complete row of a running solve's force file without holding it or reading all of it.</summary>
internal static class CfdForceTail
{
    private const int Block = 8192;

    /// <summary>The last complete row's iteration, Cl and Cd; null when there is none yet or the file cannot be read now.</summary>
    public static (int Iteration, double Cl, double Cd)? Read(string caseDirectory)
    {
        try
        {
            if (CfdOutputHarvester.FindLatestPostProcessingFile(caseDirectory, "forceCoeffs", "coefficient.dat") is not { } path) return null;
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            string head = ReadBlock(stream, 0);
            string? header = head.Split('\n').LastOrDefault(l => l.StartsWith("# Time", StringComparison.Ordinal));
            if (header is null) return null;
            string[] names = Fields(header[1..]);
            int cl = Array.IndexOf(names, "Cl"), cd = Array.IndexOf(names, "Cd");
            if (cl < 0 || cd < 0) return null;

            string tail = ReadBlock(stream, Math.Max(0, stream.Length - Block));
            int end = tail.LastIndexOf('\n');   // the solver may be part-way through the next row
            if (end <= 0) return null;
            int start = tail.LastIndexOf('\n', end - 1) + 1;
            if (start == 0 && stream.Length > Block) return null;
            string[] row = Fields(tail[start..end]);
            return row.Length == names.Length && row[0][0] != '#' && Number(row[0]) is { } time && Number(row[cl]) is { } clValue && Number(row[cd]) is { } cdValue
                ? ((int)time, clValue, cdValue)
                : null;
        }
        catch (IOException) { return null; }
        catch (UnauthorizedAccessException) { return null; }
    }

    private static string ReadBlock(FileStream stream, long from)
    {
        stream.Position = from;
        var buffer = new byte[Block];
        return Encoding.ASCII.GetString(buffer, 0, stream.ReadAtLeast(buffer, Block, throwOnEndOfStream: false));
    }

    private static string[] Fields(string line) => line.Split([' ', '\t', '\r'], StringSplitOptions.RemoveEmptyEntries);

    private static double? Number(string text) =>
        double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double v) && double.IsFinite(v) ? v : null;
}
