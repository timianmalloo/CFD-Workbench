using System.Globalization;
using System.Security.Cryptography;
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
            double top = CrestHeight(height);
            Assert.True(Math.Abs(top / percent - crest) < 0.15, FormattableString.Invariant($"{name}: the crest is {top / percent:0.00} % of the half span"));
            Assert.InRange(Array.IndexOf(height, height.Aggregate(Math.Max)), 22, 40);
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

    /// <summary>The highest of the heights over the root; a height that is no number makes it none (FR-355).</summary>
    private static double CrestHeight(double[] height) => height.Aggregate(Math.Max) - height[0];

    [Fact]
    public void Family_AHeightThatIsNoNumber_HasNoCrest() => Assert.True(double.IsNaN(CrestHeight([0, double.NaN, 1])), "the height that is no number was skipped");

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
    /// A table that was replaced says so. table-log.txt ends with the line that names this table by its hash: what the replacement cost against
    /// the parent's table, and the file with the reason. table.py check holds that line against the parent on main, which needs git's history.
    /// </summary>
    [Fact]
    public void Family_TheTableIsTheOneThatItsLogNames()
    {
        string last = File.ReadAllText(Path.Combine(Path.GetDirectoryName(Table)!, "table-log.txt")).ReplaceLineEndings("\n").Split('\n', StringSplitOptions.RemoveEmptyEntries)[^1];
        string hash = Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(Table)));
        Assert.True(last == "first table: sha256 " + hash || last.StartsWith("table replaced: ", StringComparison.Ordinal) && last.Contains($"; sha256 {hash} after ", StringComparison.Ordinal),
            $"table.tsv was changed, and table-log.txt does not say so: its last line is '{last}', the table is {hash}. Use table.py replace, which needs a reason file.");
    }

    /// <summary>An exception inside one wing is a row of that wing: the other wings are still measured.</summary>
    [Fact]
    public void Family_AnExceptionInOneWing_IsTheRowCrash_AndARefusalIsRefused()
    {
        var wing = WingFamily.All().Single(w => w.Name == "base");
        var crash = Fields(WingFamilyMeasure.Row(wing, 1.40, (_, _) => throw new IndexOutOfRangeException()));
        Assert.Equal(("base", "1.40", "crash", nameof(IndexOutOfRangeException), "-"), (crash["wing"], crash["cell_um"], crash["result"], crash["failed"], crash["weight"]));
        var refused = Fields(WingFamilyMeasure.Row(wing, 1.40, (_, _) => throw new ContractError("CFD-MESH-TIP", "x")));
        Assert.Equal(("refused", "CFD-MESH-TIP"), (refused["result"], refused["failed"]));
        var unread = Fields(WingFamilyMeasure.Row(new WingFamily.Wing("base", "unread", () => throw new IOException()), 1.40));
        Assert.Equal(("crash", nameof(IOException)), (unread["result"], unread["failed"]));
    }

    /// <summary>
    /// The compact set: a witness for each regime of the mesher, and each one is proved to see a fault planted there (plant.sh). radius10 stands
    /// for the tip, base for the nose pole and for the trailing edge, hard-r37 for a bent tip; winglet-45 for a steep bend that passes.
    /// Every measure must be the table's, better or worse: a changed mesher comes with a new table, and that with its line in table-log.txt.
    /// </summary>
    [Theory]
    [InlineData("radius10")]
    [InlineData("base")]
    [InlineData("hard-r37")]
    [InlineData("winglet-45")]
    public void Family_CompactSet_MeshesAsTheTableSays(string name)
    {
        const double Cell = 1.40;
        var held = Read(Table)[Key(name, Cell)];
        var now = Fields(WingFamilyMeasure.Row(WingFamily.All().Single(w => w.Name == name), Cell));
        var changed = WingFamilyMeasure.Columns.Where(c => c is not ("seconds" or "processor") && !c.EndsWith("_at", StringComparison.Ordinal) && !Same(held[c], now[c]))
            .Select(c => $"{c} {held[c]} -> {now[c]}").ToArray();
        Assert.True(changed.Length == 0, FormattableString.Invariant($"{name} at {Cell:0.00} um is not as in table.tsv: ") + string.Join("; ", changed));
    }

    /// <summary>
    /// Equal text, or two finite numbers that differ by at most 0.2 %, or by one and a half steps of the last digit that the table keeps: the last
    /// bits of a coordinate differ between x64 and ARM64. No number that is not finite equals another.
    /// </summary>
    private static bool Same(string before, string after)
    {
        if (!double.TryParse(before, NumberStyles.Float, CultureInfo.InvariantCulture, out double a) || !double.TryParse(after, NumberStyles.Float, CultureInfo.InvariantCulture, out double b))
            return before == after;
        if (!double.IsFinite(a) || !double.IsFinite(b)) return false;
        int point = before.IndexOf('.', StringComparison.Ordinal);
        if (point < 0) return before == after;
        return Math.Abs(b - a) <= Math.Max(0.002 * Math.Abs(a), 1.5 * Math.Pow(10, point + 1 - before.Length));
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
