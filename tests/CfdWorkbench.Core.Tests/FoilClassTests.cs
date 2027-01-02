using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using CfdWorkbench.Core;
using CfdWorkbench.Core.CfdRun;
using Xunit;

namespace CfdWorkbench.Core.Tests;

/// <summary>
/// The class of a foil (FR-374, docs/design/foil-classes.md) held against docs/proof/foil-classes/classes.tsv, which a program and a script of their
/// own made from the 88 wings. They are xunit tests of their own, as those of the wing family.
/// </summary>
public class FoilClassTests
{
    private static readonly FoilMeasures Plain = new(0.1, 0.6, 0, false, 1.3, 0, 0.12, 0.12, 0.072, 0.00864);

    private static Dictionary<string, string[]> Table()
    {
        string[][] lines = [.. File.ReadAllText(Path.Combine(PlacementTests.RepoRoot(), "docs", "proof", "foil-classes", "classes.tsv")).ReplaceLineEndings("\n").Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(l => l.Split('\t'))];
        Assert.Equal(["set", "wing", "class", "also", "recommended", "today", "slope", "face_share", "tightest_turn_mm", "tc_min", "tc_max", "tip_chord_mm", "front_angle_deg", "front_corner_deg"], lines[0]);
        return lines.Skip(1).ToDictionary(l => l[1], StringComparer.Ordinal);
    }

    /// <summary>What the product says of a foil, against its row: the class, the other rules, the mesher, and every measure.</summary>
    private static string? Differs(string name, byte[] source, Dictionary<string, string[]> table)
    {
        string[] row = table[name];
        var m = FoilClassRule.Measure(source);
        var foil = FoilClassRule.Of(m);
        string said = $"{foil.Class}/{string.Join(',', foil.Also.DefaultIfEmpty("-"))}/{FoilClassRule.ProvenMesher(foil) ?? "none"}";
        if (said != $"{row[2]}/{row[3]}/{row[4]}") return $"{name}: {said}, the table has {row[2]}/{row[3]}/{row[4]}";
        double?[] values = [m.OutlineSlope, m.TipFaceShare, m.TightestTurnMeters * 1000, m.LeastThickness, m.GreatestThickness, m.TipChordMeters * 1000, m.FrontAngleDeg, m.FrontCornerDeg];
        for (int i = 0; i < values.Length; i++)
            if (values[i] is not { } v || Math.Abs(v - double.Parse(row[6 + i], CultureInfo.InvariantCulture)) > (i is 1 or 3 or 4 ? 1.1e-6 : 1.1e-4)) return $"{name}: measure {i} is {values[i]}, the table has {row[6 + i]}";
        return null;
    }

    [Fact]
    public void EachOfThe88Wings_HasTheClassOfTheTable_AndThe57KeepTodaysMesher()
    {
        var table = Table();
        var wings = WingFamily.All();
        string[] wrong = [.. wings.AsParallel().Select(w => Differs(w.Name, w.Source(), table)).OfType<string>()];
        Assert.True(wrong.Length == 0, string.Join("; ", wrong));
        string[] kept = [.. wings.Select(w => w.Name).Where(n => table[n][5] == "as drawn")];
        Assert.Equal(57, kept.Length);
        Assert.All(kept, n => Assert.Equal(WingShapeDeviation.StructuredMesher, table[n][4]));
    }

    [Fact]
    public void FoilsOnBothSidesOfALimit_AndWithTwoTroubles_HaveTheClassOfTheTable()
    {
        var table = Table();
        byte[] closing = WingFamily.All().Single(w => w.Name == "closing-sheared-ellipse").Source();
        string plain = Encoding.UTF8.GetString(WingFamily.Draw(new()));
        string bent = new Regex(@"dihedral cv \{[^}]*\}").Match(Encoding.UTF8.GetString(WingFamily.Draw(new() { Winglet = 70, Droop = 0 }))).Value;
        string metres = new Regex(@"\(([0-9.]+), ([-0-9.]+)\)").Replace(bent, m => FormattableString.Invariant($"({m.Groups[1].Value}, {double.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture) / 1000 * 0.4417 / 0.45:0.000000000})"));
        var foils = new (string Name, byte[] Source)[]
        {
            ("probe slope 0.54999", WingFamily.Draw(new() { Root = 150, Tip = 100, Sweep = 20, LeadingTurn = 0.54999 })),
            ("probe slope 0.55001", WingFamily.Draw(new() { Root = 150, Tip = 100, Sweep = 20, LeadingTurn = 0.55001 })),
            ("probe narrow tip 43.92", WingFamily.Draw(new() { Tip = 43.92 })),
            ("probe narrow tip 44", WingFamily.Draw(new() { Tip = 44 })),
            ("probe half span 50", WingFamily.Draw(new() { HalfSpan = 50, Sweep = 4 })),
            ("closing-sheared-ellipse corners none", FoilSource.PatchCorners(closing, TipCorners.None)),
            ("closing-sheared-ellipse round tip", FoilSource.PatchCorners(closing, new TipCorners(0, 0, true))),
            ("probe closing with winglet 70", Dihedral(Encoding.UTF8.GetString(closing), metres)),
            ("recipe-SweptInflectedSurf tip chord 10 and round tip", Trial("recipe-SweptInflectedSurf-tip-chord-10-and-round-tip")),
            ("hard-FOIL1 round tip", Trial("hard-FOIL1-round-tip")),
            ("recipe-Bell tip chord 14 and round tip", Trial("recipe-Bell-tip-chord-14-and-round-tip")),
            ("proposal gull smooth", Dihedral(plain, Height("0, 0, 0, 0, 0.5, 0.5, 0.75, 0.75, 1, 1, 1, 1",
                "(0, 0), (0.166666667, 0), (0.333333333, 9), (0.583333333, 9), (0.666666667, -4.5), (0.833333333, -4.5), (0.916666667, -2.25), (1, 0)", 8))),
            ("proposal polyhedral", Dihedral(plain, Height("0, 0, 0, 0, 0.5, 0.5, 0.5, 0.75, 0.75, 0.75, 1, 1, 1, 1",
                "(0, 0), (0.166666667, 3), (0.333333333, 6), (0.5, 9), (0.583333333, 4.5), (0.666666667, 0), (0.75, -4.5), (0.833333333, -3), (0.916666667, -1.5), (1, 0)", 10)))
        };
        string[] wrong = [.. foils.AsParallel().Select(f => Differs(f.Name, f.Source, table)).OfType<string>()];
        Assert.True(wrong.Length == 0, string.Join("; ", wrong));

    }

    private static byte[] Dihedral(string text, string curve) => Encoding.UTF8.GetBytes(new Regex(@"dihedral cv \{[^}]*\}").Replace(text, curve));
    private static string Height(string knots, string points, int count) =>
        $"dihedral cv {{ degree 3 knots [{knots}] points [{points}] ids [{string.Join(", ", Enumerable.Range(0, count).Select(i => $"\"cv-{i}\""))}] }}";
    private static byte[] Trial(string file) => File.ReadAllBytes(Path.Combine(PlacementTests.RepoRoot(), "docs", "proof", "foil-classes", "trials", file + ".foil"));

    /// <summary>
    /// The change that a card names was made on this wing and the wing classified again with every measure: tip30's tip of 5.28 mm is 17.6 % thick, so
    /// it leaves the thin sections for the thick ones and is not offered.
    /// </summary>
    [Fact]
    public void AnEditIsOffered_OnlyWhereTheEditedWing_ClassifiedWhole_HasAMesher()
    {
        var family = WingFamily.All().ToDictionary(w => w.Name, StringComparer.Ordinal);
        string plain = Encoding.UTF8.GetString(WingFamily.Draw(new()));
        byte[] crest = Dihedral(plain, Height("0, 0, 0, 0, 0.5, 0.5, 0.5, 0.75, 0.75, 0.75, 1, 1, 1, 1",
            "(0, 0), (0.166666667, 3), (0.333333333, 6), (0.5, 9), (0.583333333, 4.5), (0.666666667, 0), (0.75, -4.5), (0.833333333, -3), (0.916666667, -1.5), (1, 0)", 10));
        foreach (var (what, source, named, edit) in new (string, byte[], string, string?)[]
                 {
                     ("tip30", family["tip30"].Source(), FoilClassRule.ThinSection, null), ("a tip of 40 mm", WingFamily.Draw(new() { Tip = 40 }), FoilClassRule.ThinSection, FoilEdit.ThickerTip),
                     ("thickness7", family["thickness7"].Source(), FoilClassRule.ThinSection, FoilEdit.Thicker), ("thickness18", family["thickness18"].Source(), FoilClassRule.ThickSection, FoilEdit.Thinner),
                     ("a thin wing with a narrow tip", WingFamily.Draw(new() { Tip = 40, Thickness = 0.07 }), FoilClassRule.ThinSection, null),
                     ("winglet45", family["winglet45"].Source(), FoilClassRule.Winglet, FoilEdit.LowerAngle), ("a cap", FoilSource.PatchTipCap(WingFamily.Draw(new()), "rounded"), FoilClassRule.RoundedCap, FoilEdit.OpenTip),
                     ("a crest with corners", crest, FoilClassRule.FrontCorner, FoilEdit.SmoothCrest), ("a cap on a thin wing", FoilSource.PatchTipCap(family["thickness7"].Source(), "rounded"), FoilClassRule.RoundedCap, null)
                 })
        {
            var foil = FoilClassRule.Of(source, TestContext.Current.CancellationToken);
            Assert.Equal((what, named, edit), (what, foil.Class, foil.Edit));
            Assert.Equal((what, edit is null), (what, MeshCards.ChangeOf(foil) is null));
            if (edit is not null) Assert.Equal((what, FoilClassRule.PlainTip), (what, FoilClassRule.Of(FoilEdit.Of(source, foil)!.Value.Changed, TestContext.Current.CancellationToken).Class));
        }
        var thick = FoilClassRule.Of(FoilEdit.Of(family["tip30"].Source(), FoilClassRule.Of(family["tip30"].Source(), TestContext.Current.CancellationToken))!.Value.Changed, TestContext.Current.CancellationToken);
        Assert.Equal((FoilClassRule.ThickSection, 0.176), (thick.Class, Math.Round(thick.Measures.Single(m => m.Name == FoilClassRule.Greatest).Value!.Value, 3)));
    }

    /// <summary>Five of the 57 wings that are kept as drawn have the mesh of main before this step (bb867699a), coordinate for coordinate at a micrometre, on both processors.</summary>
    [Fact]
    public void KeptWings_HaveTheMeshOfMain()
    {
        var family = WingFamily.All().ToDictionary(w => w.Name, StringComparer.Ordinal);
        foreach (var (name, cells, edge, hash) in KeptMeshes)
        {
            var mesh = StructuredWingMesh.Build(family[name].Source(), 1.4e-6, new DomainExtents(), cancellation: TestContext.Current.CancellationToken);
            Assert.Equal((name, cells, hash), (name, mesh.Cells, StructuredWingMeshTests.ContentHash(mesh, edge).Hash));
        }
    }

    private static readonly (string Name, int Cells, double Edge, string Hash)[] KeptMeshes =
    [
        ("survey-w01", 4894063, 0.333379089819573, "44bae3a1f3ce7d30a910204b9de39b8f356ee42b63e521b6b00c8b5269428bad"),
        ("tip44", 5460297, 0.55828923682202, "4917316229c26979308a02a9c7a82ca5d10177cbfcb9f2dfe3bbebf432097c8d"),
        ("thickness15", 4915526, 0.8539663927094807, "435b8b03d267d988222ce897c38634746dedeb89e43627cb21cd6b4293d22941"),
        ("winglet45", 4876808, 0.4633780196963926, "c535f6a6d57138b46df0cb589cb9d5b2e168d958cc8a541274080be620a8b659"),
        ("crest8", 4876618, 0.17883536301815184, "36a909b97b323cff4ff7289859e9bc4bdfb500620a6ad0f0964c54bdb0e7fbf4"),
    ];

    /// <summary>A shown wing stands for its own combination: the share of one with the turn of another is no closing tip, and one measure outside gives no mesher.</summary>
    [Fact]
    public void AClosingTip_IsHeldAgainstOneShownWing_NeverAMixture()
    {
        foreach (var w in FoilClassRule.ShownWings)
        {
            var itself = new FoilMeasures(w.Slope, w.TipFaceShare, w.TurnMm / 1000, false, w.FrontAngleDeg, 0, w.LeastThickness, w.GreatestThickness, 0.005, w.TipThicknessMm / 1000);
            Assert.Equal((FoilClassRule.ClosingTip, FoilClassRule.ClosingTipMesher), (FoilClassRule.Of(itself).Class, FoilClassRule.ProvenMesher(FoilClassRule.Of(itself))));
            foreach (var harder in new[]
                     {
                         itself with { OutlineSlope = w.Slope + 0.2 }, itself with { LeastThickness = w.LeastThickness - 0.001 }, itself with { GreatestThickness = w.GreatestThickness + 0.001 },
                         itself with { TipThicknessMeters = itself.TipThicknessMeters - 2e-5 }, itself with { FrontAngleDeg = 15 }, itself with { RoundedCap = true }
                     })
                Assert.Equal((FoilClassRule.ClosingTip, null), (FoilClassRule.Of(harder).Class, FoilClassRule.ProvenMesher(FoilClassRule.Of(harder))));
        }
        var ellipse = FoilClassRule.ShownWings[0];
        var swept = FoilClassRule.ShownWings[^1];
        Assert.True(swept.TipFaceShare > ellipse.TipFaceShare && swept.TurnMm > ellipse.TurnMm, "the case: each is harder than the other in one measure");
        var mixed = FoilClassRule.Of(new FoilMeasures(5, swept.TipFaceShare, ellipse.TurnMm / 1000, false, 5, 0, 0.1, 0.11, 0.006, 0.0006));
        Assert.Equal(FoilClassRule.CorneredTip, mixed.Class);
    }

    [Fact]
    public void TheOrderDecides_WhenTwoRulesHold_AndTheOthersAreKept()
    {
        Assert.Equal((FoilClassRule.PlainTip, 0), (FoilClassRule.Of(Plain).Class, FoilClassRule.Of(Plain).Also.Count));
        // Every rule at once but the two that exclude another: each one taken away in order leaves the next as the class.
        var all = Plain with { FrontCornerDeg = 9, OutlineSlope = 2, RoundedCap = true, FrontAngleDeg = 70, LeastThickness = 0.05, GreatestThickness = 0.2 };
        var far = new CfdShapeDeviation("import", 1, false, null, [new CfdShapeRegion(WingShapeDeviation.Surface, 0.001, null, 1, 0)], 1);
        var foil = FoilClassRule.Of(all, far);
        Assert.Equal(FoilClassRule.NotALoft, foil.Class);
        Assert.Equal([FoilClassRule.FrontCorner, FoilClassRule.CorneredTip, FoilClassRule.RoundedCap, FoilClassRule.SteepWinglet, FoilClassRule.ThinSection, FoilClassRule.ThickSection], foil.Also);
        Assert.Equal(FoilClassRule.FrontCorner, FoilClassRule.Of(all).Class);
        Assert.True(FoilClassRule.IsWinglet(foil) && !FoilClassRule.IsWinglet(FoilClassRule.Of(Plain)) && FoilClassRule.IsWinglet(FoilClassRule.Of(Plain with { FrontAngleDeg = 45 })));
        // At the limit itself a foil is inside; a hair past it is not.
        foreach (var (inside, outside, named) in new[]
                 {
                     (Plain with { FrontAngleDeg = 19.2438 }, Plain with { FrontAngleDeg = 19.2439 }, FoilClassRule.Winglet),
                     (Plain with { LeastThickness = 0.09 }, Plain with { LeastThickness = 0.089999 }, FoilClassRule.ThinSection),
                     (Plain with { GreatestThickness = 0.15 }, Plain with { GreatestThickness = 0.150001 }, FoilClassRule.ThickSection),
                     (Plain with { FrontCornerDeg = 0.0261 }, Plain with { FrontCornerDeg = 0.0262 }, FoilClassRule.FrontCorner)
                 })
            Assert.Equal((FoilClassRule.PlainTip, named), (FoilClassRule.Of(inside).Class, FoilClassRule.Of(outside).Class));
        Assert.Equal((FoilClassRule.Winglet, FoilClassRule.SteepWinglet), (FoilClassRule.Of(Plain with { FrontAngleDeg = 45 }).Class, FoilClassRule.Of(Plain with { FrontAngleDeg = 45.0001 }).Class));
    }

    [Fact]
    public void AMeasureThatIsNoNumber_GivesNoClass()
    {
        foreach (var broken in new[]
                 {
                     Plain with { OutlineSlope = double.NaN }, Plain with { TipFaceShare = double.NaN }, Plain with { TightestTurnMeters = double.NaN }, Plain with { FrontAngleDeg = double.PositiveInfinity },
                     Plain with { FrontCornerDeg = double.NaN }, Plain with { LeastThickness = double.NaN }, Plain with { GreatestThickness = double.NaN }, Plain with { TipChordMeters = double.NaN },
                     Plain with { TipThicknessMeters = double.NaN }
                 })
            Assert.Equal("CFD-CLASS-MEASURE", Assert.Throws<ContractError>(() => FoilClassRule.Of(broken)).Code);
        var none = FoilClassRule.Of(Plain with { TightestTurnMeters = null });
        Assert.Null(none.Measures.Single(m => m.Name == FoilClassRule.Turn).Value);
    }
}
