using System.Diagnostics;
using System.Globalization;
using System.Runtime.CompilerServices;

namespace CfdWorkbench.Core.Tests;

/// <summary>What the wings need of the Core tests: where the repository is, from the place of WingFamily.cs, which calls it.</summary>
internal static class PlacementTests
{
    internal static string RepoRoot([CallerFilePath] string self = "") => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(self)!, "..", ".."));
}

internal static class Program
{
    private const string HeldBackOpen = "held-back-open";
    private const double StepSeconds = 240;

    /// <summary>&lt;out.tsv&gt; &lt;names or groups by their beginning, or nothing for all&gt; &lt;first cells in um&gt;. It stops between two meshes after four minutes.</summary>
    private static void Main(string[] args)
    {
        string path = args[0];
        string[] names = args[1].Split(',', StringSplitOptions.RemoveEmptyEntries);
        double[] cells = [.. args[2].Split(',').Select(c => double.Parse(c, CultureInfo.InvariantCulture))];
        bool open = names is [HeldBackOpen];
        if (!open && names.Any(n => n.StartsWith("held", StringComparison.Ordinal)))
            throw new InvalidOperationException("the held-back wings are not measured while a remedy is being chosen (WingFamily.HeldBack)");
        var wings = open ? WingFamily.HeldBack() : [.. WingFamily.All().Where(w => names.Length == 0 || names.Any(n => w.Name.StartsWith(n, StringComparison.Ordinal) || w.Group == n))];
        if (wings.Count == 0) throw new InvalidOperationException($"no wing or group begins with '{args[1]}'");

        string head = string.Join('\t', WingFamilyMeasure.Columns);
        if (!File.Exists(path)) File.WriteAllText(path, head + "\n");
        string[] lines = File.ReadAllLines(path);
        if (lines[0] != head) throw new InvalidOperationException($"{path} has other columns than this program");
        var done = lines.Skip(1).Select(l => l.Split('\t')).Select(f => (f[1], f[2])).ToHashSet();
        var left = wings.SelectMany(w => cells.Select(c => (Wing: w, Cell: c))).Where(m => !done.Contains((m.Wing.Name, m.Cell.ToString("0.00", CultureInfo.InvariantCulture)))).ToList();
        var clock = Stopwatch.StartNew();
        while (left.Count > 0 && clock.Elapsed.TotalSeconds < StepSeconds)
        {
            File.AppendAllText(path, WingFamilyMeasure.Row(left[0].Wing, left[0].Cell) + "\n");
            left.RemoveAt(0);
        }
        File.WriteAllText(path + ".left", left.Count.ToString(CultureInfo.InvariantCulture));
    }
}
