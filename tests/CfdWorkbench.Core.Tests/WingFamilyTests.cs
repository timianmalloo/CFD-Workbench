using System.Diagnostics;
using System.Globalization;
using CfdWorkbench.Core;
using Xunit;

namespace CfdWorkbench.Core.Tests;

/// <summary>
/// The wing family (WingFamily.cs): its data on every run, a compact set of meshes against the stored table on every run, and the whole
/// family on demand (docs/proof/wing-family/run.sh). They are xunit tests of their own, so that no registration list changes.
/// </summary>
public class WingFamilyTests
{
    private static readonly double[] Cells = [1.40, 1.15];

    private static string Table => Path.Combine(PlacementTests.RepoRoot(), "docs", "proof", "wing-family", "table.tsv");

    [Fact]
    public void Family_EveryWingIsOneTheProductAccepts_AndIsTheWingItsNameSays()
    {
        var wings = WingFamily.All();
        var held = WingFamily.HeldBack();
        Assert.Equal(88, wings.Count);
        Assert.Equal(12, held.Count);
        Assert.Equal(100, wings.Concat(held).Select(w => w.Name).Distinct(StringComparer.Ordinal).Count());
        string[] refused = [.. wings.AsParallel().Where(w => !WingFamily.Certified(w.Source())).Select(w => w.Name)];
        Assert.True(refused.Length == 0, "not certified: " + string.Join(", ", refused));

        byte[] Of(string name) => wings.Single(w => w.Name == name).Source();
        // Each pair stands on both sides of the place where the mesher changes its method.
        // The tip chord stays over 48 mm, so that only the slope differs between the two.
        foreach (string rail in new[] { "slope-le", "slope-te" })
        {
            Assert.InRange(WingFamily.TipSlope(Of(rail + "0.545")), 0.54, 0.5499);
            Assert.InRange(WingFamily.TipSlope(Of(rail + "0.555")), 0.5501, 0.56);
            var tip = Placement.PlacedSections(Of(rail + "0.555"), [1.0], [0.0, 1.0], TestContext.Current.CancellationToken)[0];
            Assert.InRange(tip.Upper[^1].X - tip.Upper[0].X, 0.06, 0.2);
        }
        foreach (string wing in new[] { "chord47.9-t9", "chord48.1-t9", "chord47.9-t14", "chord48.1-t14" })
        {
            var tip = Placement.PlacedSections(Of(wing), [1.0], [0.0, 1.0], TestContext.Current.CancellationToken)[0];
            Assert.Equal(double.Parse(wing[5..9], CultureInfo.InvariantCulture), (tip.Upper[^1].X - tip.Upper[0].X) * 1000, 1);
        }
        // A gull has its crest where and as high as its name says, and a tip 8 % below the root.
        foreach (var (name, crest) in new[] { ("crest2", 2.0), ("crest5", 5), ("crest8", 8), ("closing-sheared-ellipse-gull5", 5) })
        {
            byte[] source = Of(name);
            double percent = Placement.TipOf(source).HalfSpanMeters / 100;
            var height = Placement.PlacedSections(source, [.. Enumerable.Range(0, 101).Select(i => i / 100.0)], [0.0, 1.0], TestContext.Current.CancellationToken).Select(s => s.Upper[^1].Z).ToArray();
            double top = height.Max() - height[0];
            Assert.True(Math.Abs(top / percent - crest) < 0.15, FormattableString.Invariant($"{name}: the crest is {top / percent:0.00} % of the half span"));
            Assert.InRange(Array.IndexOf(height, height.Max()), 22, 40);
        }
        // A winglet reaches its angle at the tip.
        foreach (double angle in new[] { -45.0, -70, 45, 70 })
        {
            byte[] source = Of(FormattableString.Invariant($"winglet{angle}"));
            var s = Placement.PlacedSections(source, [0.99, 1.0], [0.0, 1.0], TestContext.Current.CancellationToken);
            double run = 0.01 * Placement.TipOf(source).HalfSpanMeters;
            Assert.Equal(angle, Math.Atan2(s[1].Upper[0].Z - s[0].Upper[0].Z, run) * 180 / Math.PI, 0.6);
        }
    }

    /// <summary>
    /// No result of a held-back wing is in the table: a remedy tuned on it could not be judged by it.
    /// </summary>
    [Fact]
    public void Family_TheTableHoldsEveryWingOnce_AndNoHeldBackOne()
    {
        var rows = Read(Table);
        Assert.Equal(WingFamily.All().SelectMany(w => Cells.Select(c => Key(w.Name, c))).Order(StringComparer.Ordinal), rows.Keys.Order(StringComparer.Ordinal));
        Assert.DoesNotContain(rows.Values, r => r["group"] == "held-back");
    }

    /// <summary>
    /// The compact set, one wing for each way in which the mesher works: a rounded corner, a steep closing tip with a crest, and a steep bend.
    /// A result other than the table's fails here, better or worse: a changed mesher comes with a new table.
    /// </summary>
    [Theory]
    [InlineData("recipe-Tapered", 1.40)]
    [InlineData("closing-sheared-ellipse-gull5", 1.40)]
    [InlineData("winglet-45", 1.40)]
    public void Family_CompactSet_MeshesAsTheTableSays(string name, double cell)
    {
        var held = Read(Table)[Key(name, cell)];
        var now = Fields(WingFamilyMeasure.Row(WingFamily.All().Single(w => w.Name == name), cell));
        Assert.Equal((held["revision"], held["result"], held["failed"], held["cells"]), (now["revision"], now["result"], now["failed"], now["cells"]));
        foreach (string column in new[] { "margin", "skewness", "weight", "growth_max", "ratio_layers", "ratio_core_seam", "ratio_tip_plane", "h_nose_um", "h_tip_um", "h_cap_um", "deviation_mm" })
        {
            double before = double.Parse(held[column], CultureInfo.InvariantCulture), after = double.Parse(now[column], CultureInfo.InvariantCulture);
            Assert.True(Math.Abs(after - before) <= 0.002 * Math.Max(1, Math.Abs(before)), $"{name}: {column} is {now[column]}, and {held[column]} in the table");
        }
    }

    /// <summary>
    /// The whole family or a part, on demand. CFD_WING_FAMILY_OUT is the file that holds the rows so far: a row that is there is not
    /// measured again. CFD_WING_FAMILY_SECONDS stops it between two meshes, so that a long run is a chain of short steps. CFD_WING_FAMILY names wings or
    /// groups by their beginning, with commas; CFD_WING_FAMILY_CELLS the first cells in micrometres.
    /// </summary>
    [Fact(Explicit = true)]
    public void Family_OnDemand()
    {
        static string? Set(string name) => Environment.GetEnvironmentVariable(name) is { Length: > 0 } v ? v : null;
        string path = Set("CFD_WING_FAMILY_OUT") ?? throw new InvalidOperationException("CFD_WING_FAMILY_OUT names no file");
        string[]? names = Set("CFD_WING_FAMILY")?.Split(',');
        double seconds = double.Parse(Set("CFD_WING_FAMILY_SECONDS") ?? "240", CultureInfo.InvariantCulture);
        double[] cells = Set("CFD_WING_FAMILY_CELLS")?.Split(',').Select(c => double.Parse(c, CultureInfo.InvariantCulture)).ToArray() ?? Cells;
        bool open = Set("CFD_WING_FAMILY_HELD_BACK") == "open";
        if (!open && names?.Any(n => n.StartsWith("held", StringComparison.Ordinal)) == true)
            throw new InvalidOperationException("the held-back wings are not measured while a remedy is being chosen (WingFamily.HeldBack)");
        var clock = Stopwatch.StartNew();
        // A Core test writes no file: each row is printed, and run.sh keeps it.
        Console.WriteLine("WING-HEAD\t" + string.Join('\t', WingFamilyMeasure.Columns));
        var done = File.Exists(path) ? Read(path) : [];
        int left = 0;
        foreach (var wing in open ? WingFamily.HeldBack() : WingFamily.All())
            foreach (double cell in cells)
            {
                if (names is not null && !names.Any(n => wing.Name.StartsWith(n, StringComparison.Ordinal) || wing.Group == n) || done.ContainsKey(Key(wing.Name, cell))) continue;
                if (clock.Elapsed.TotalSeconds > seconds) { left++; continue; }
                Console.WriteLine("WING-ROW\t" + WingFamilyMeasure.Row(wing, cell));
            }
        Console.WriteLine(FormattableString.Invariant($"WING-LEFT\t{left}"));
    }

    private static string Key(string wing, double cell) => FormattableString.Invariant($"{wing} {cell:0.00}");

    private static Dictionary<string, string> Fields(string line) =>
        WingFamilyMeasure.Columns.Zip(line.Split('\t')).ToDictionary(p => p.First, p => p.Second, StringComparer.Ordinal);

    private static Dictionary<string, Dictionary<string, string>> Read(string path)
    {
        string[] lines = File.ReadAllText(path).ReplaceLineEndings("\n").Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(string.Join('\t', WingFamilyMeasure.Columns), lines[0]);
        return lines.Skip(1).Select(Fields).ToDictionary(r => r["wing"] + " " + r["cell_um"], StringComparer.Ordinal);
    }
}
