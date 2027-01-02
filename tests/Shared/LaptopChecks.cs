using System.Runtime.CompilerServices;

namespace CfdWorkbench.Tests;

/// <summary>A wall-clock budget was passed. Only this failure of a timed check may be outvoted by two other samples.</summary>
internal sealed class BudgetException(string message) : InvalidOperationException(message);

/// <summary>A budget was passed while other work held the machine, so the sample proves nothing (Ruling 81). It is no failure and no pass.</summary>
internal class LoadMissException(string line) : Exception(line);

/// <summary>The list tests/laptop-checks.txt: which checks are timed or take the GPU, so that a join runs them on the laptop.</summary>
internal static class LaptopChecks
{
    private static readonly Lazy<Dictionary<string, string>> kinds = new(() => Read(File.ReadAllLines(ListPath())));

    /// <summary>Set for a hosted run: the timed checks print a SKIP line there and run on the laptop.</summary>
    public static bool Hosted { get; } = Environment.GetEnvironmentVariable("CFD_HOSTED_RUN") == "1";

    /// <summary>Set by tools/laptop-checks.sh: a check of the kind gpu fails when it did not get the hardware adapter.</summary>
    public static bool GpuRequired { get; } = Environment.GetEnvironmentVariable("CFD_REQUIRE_GPU") == "1";

    /// <summary>timed, drag, gpu or readiness; null for a check that is not in the list.</summary>
    public static string? Kind(string name) => kinds.Value.GetValueOrDefault(name);

    /// <summary>True when this run leaves the check to the laptop.</summary>
    public static bool LeftToTheLaptop(string name) => Hosted && Kind(name) is "timed" or "drag";

    /// <summary>
    /// The bound of a wait that guards against a hang and judges no speed. A hosted runner can take twice as long as another, so there each
    /// such wait has at least 60 s, half of the limit of a suite. A bound under 1 s is the subject of its check and stays.
    /// </summary>
    public static TimeSpan HangBound(TimeSpan asked, bool hosted) =>
        hosted && asked >= TimeSpan.FromSeconds(1) && asked < TimeSpan.FromSeconds(60) ? TimeSpan.FromSeconds(60) : asked;

    public static Dictionary<string, string> Read(IEnumerable<string> lines)
    {
        var found = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (string line in lines.Where(line => line.Trim().Length > 0 && line[0] != '#'))
        {
            string[] fields = line.Split('|', StringSplitOptions.TrimEntries);
            if (fields.Length != 4 || fields[3] is not ("timed" or "drag" or "gpu" or "readiness") || !found.TryAdd(fields[2], fields[3]))
                throw new InvalidDataException("tests/laptop-checks.txt: not `project | mode | check | timed, drag, gpu or readiness`, or a check twice: " + line);
        }
        return found;
    }

    private static readonly List<string> figures = [];

    /// <summary>A check whose median of three is judged.</summary>
    public static bool MedianJudged(string name) => Kind(name) is "timed" or "readiness";

    /// <summary>Notes the figure of a budget that is judged elsewhere (DesktopChecks.RequireFrameBudget).</summary>
    public static void Note(string figure) => figures.Add(figure);

    /// <summary>Notes the time and throws a <see cref="BudgetException"/> when it is over the budget (or at it, with <paramref name="orEqual"/>).</summary>
    public static void Budget(string what, double milliseconds, double budget, bool orEqual = false)
    {
        Judge(milliseconds, budget, orEqual, FormattableString.Invariant($"{what} {milliseconds:F1} ms of {budget:0}"));
    }

    /// <summary>As <see cref="Budget"/>, for one sample that measures several times: their median is judged, never the best of them, and each is noted.</summary>
    public static void MedianBudget(string what, IReadOnlyCollection<double> trials, double budget, bool orEqual = false)
    {
        // Sorting can hide a missing measurement below the median.
        double median = trials.All(double.IsFinite) ? trials.Order().ElementAt(trials.Count / 2) : double.NaN;
        string each = string.Join(", ", trials.Select(ms => FormattableString.Invariant($"{ms:F1}")));
        Judge(median, budget, orEqual, FormattableString.Invariant($"{what} {median:F1} ms of {budget:0} ({each})"));
    }

    /// <summary>
    /// A budget that the product misses today, with the repair open. The figure is printed at every join under the name KNOWN MISS, so it
    /// is not forgotten; it is red only over <paramref name="redOver"/>, so it cannot grow. The repair replaces the call by <see cref="Budget"/>.
    /// </summary>
    public static void KnownMiss(string what, double milliseconds, double budget, double redOver, string row)
    {
        string state = milliseconds <= budget ? "budget met: make this check judge it" : "KNOWN MISS, " + row;
        Judge(milliseconds, redOver, false, FormattableString.Invariant($"{what} {milliseconds:F1} ms of {budget:0} ({state}; red over {redOver:0})"));
    }

    private static void Judge(double milliseconds, double budget, bool orEqual, string figure)
    {
        figures.Add(figure);
        // A missing measurement is a failure, not a slow sample that two others can outvote.
        if (!double.IsFinite(milliseconds)) throw new InvalidOperationException(figure);
        if (!(orEqual ? milliseconds < budget : milliseconds <= budget)) throw new BudgetException(figure);
    }

    /// <summary>
    /// Takes three samples and judges the median (Ruling 433 D5): one over the budget passes, two fail. Every figure is
    /// printed, and the FIGURES line goes into the audit entry of the join. Two failures count before a miss under load; a miss is the
    /// outcome when neither two samples failed nor two passed. A failure of another kind ends the check at once.
    /// </summary>
    public static void MedianOfThree(string name, Action sample)
    {
        var over = new List<string>();
        LoadMissException? miss = null;
        int passed = 0;
        figures.Clear();
        try
        {
            for (int i = 1; i <= 3; i++)
            {
                try
                {
                    sample();
                    passed++;
                }
                catch (BudgetException slow) { over.Add(slow.Message); }
                catch (LoadMissException loaded) { miss ??= loaded; }
            }
        }
        finally
        {
            Console.WriteLine($"FIGURES {name} {(over.Count == 0 ? "" : $"[{over.Count} of 3 over] ")}{string.Join("; ", figures)}");
        }
        if (over.Count >= 2) throw new BudgetException($"{over.Count} of 3 samples are over the budget: {string.Join("; ", over)}");
        if (miss is not null && passed < 2) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Throw(miss);
    }

    private static string ListPath([CallerFilePath] string self = "") => Path.Combine(Path.GetDirectoryName(self)!, "..", "laptop-checks.txt");
}
