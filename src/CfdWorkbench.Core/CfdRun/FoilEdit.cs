using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace CfdWorkbench.Core.CfdRun;

/// <summary>
/// The one change of a foil that a card may name (docs/design/foil-classes.md, section 8). It is made on a copy of the foil's own source, and the
/// copy is classified whole, with every measure taken again: a thicker tip also changes the greatest thickness, and may leave the limits there.
/// </summary>
public static partial class FoilEdit
{
    public const string SmoothCrest = "smooth-crest", OpenTip = "open-tip", LowerAngle = "front-angle-19.2", Thicker = "thickness-9", ThickerTip = "tip-thickness-5.28", Thinner = "thickness-15";

    public static readonly IReadOnlyList<string> All = [SmoothCrest, OpenTip, LowerAngle, Thicker, ThickerTip, Thinner];

    /// <summary>The change that this foil's class asks for, if the changed foil has a class with a mesher in the product; else null.</summary>
    internal static string? Proven(byte[] source, CfdFoilClass foil, CancellationToken cancellation)
    {
        try
        {
            return Of(source, foil) is { } edit && FoilClassRule.ProvenMesher(FoilClassRule.Of(FoilClassRule.Measure(edit.Changed, cancellation))) == WingShapeDeviation.StructuredMesher ? edit.Name : null;
        }
        catch (ContractError) { return null; }   // a change that cannot be drawn or measured is not offered
    }

    internal static (string Name, byte[] Changed)? Of(byte[] source, CfdFoilClass foil)
    {
        double Value(string name) => foil.Measures.Single(m => m.Name == name).Value!.Value;
        return foil.Class switch
        {
            FoilClassRule.FrontCorner => (SmoothCrest, WithoutCorners(source)),
            FoilClassRule.RoundedCap => (OpenTip, FoilSource.PatchTipCap(source, "open")),
            // 19.2 as the card says it, just inside the limit of 19.2438.
            FoilClassRule.SteepWinglet or FoilClassRule.Winglet => (LowerAngle, Redrawn(source, "dihedral", (_, _, height) => height * Math.Tan(19.2 * PlacementRule.RadiansPerDegree) / Math.Tan(Value(FoilClassRule.Angle) * PlacementRule.RadiansPerDegree))),
            FoilClassRule.ThinSection when Value(FoilClassRule.Least) < FoilClassRule.MinThickness => (Thicker, Redrawn(source, "thickness", (_, _, t) => Math.Max(t, FoilClassRule.MinThickness))),
            FoilClassRule.ThinSection => (ThickerTip, Redrawn(source, "thickness", (i, last, t) => i == last ? t * FoilClassRule.MinNarrowTipThicknessMm / (1000 * Value(FoilClassRule.TipThickness)) : t)),
            FoilClassRule.ThickSection => (Thinner, Redrawn(source, "thickness", (_, _, t) => Math.Min(t, FoilClassRule.MaxThickness))),
            _ => null
        };
    }

    private static byte[] Redrawn(byte[] source, string channel, Func<int, int, double, double> value)
    {
        var curve = FoilSource.Parse(source).Definition!.Curves[channel];
        return FoilSource.PatchControlValues(source, [.. curve.Points.Select((p, i) => (channel, curve.Ids[i], value(i, curve.Points.Length - 1, p[1])))]);
    }

    /// <summary>
    /// Takes out each control point that a corner of the height curve stands on, with one of its knots: the curve then has one direction there. A
    /// corner is only possible where as many knots lie on one place as the curve's degree.
    /// </summary>
    private static byte[] WithoutCorners(byte[] source)
    {
        var height = FoilSource.Parse(source).Definition!.Curves["dihedral"];
        int[] corners = [.. Enumerable.Range(1, height.Knots.Length - 1).Where(j => height.Knots[j] is > 0 and < 1 && height.Knots[j - 1] < height.Knots[j]
            && j + height.Degree - 1 < height.Knots.Length && height.Knots[j + height.Degree - 1] == height.Knots[j])];
        string text = Encoding.UTF8.GetString(source);
        var block = HeightCurve().Match(text);
        if (corners.Length == 0 || !block.Success) throw new ContractError("DSL-PATCH");
        var (knots, points, ids) = (Parts(block.Groups["knots"].Value, ","), Parts(block.Groups["points"].Value, @"(?<=\))\s*,"), Parts(block.Groups["ids"].Value, ","));
        foreach (int j in corners.Reverse())
        {
            knots.RemoveAt(j);
            points.RemoveAt(j - 1);
            ids.RemoveAt(j - 1);
        }
        string curve = string.Create(CultureInfo.InvariantCulture, $"{block.Groups["head"].Value}knots [{string.Join(", ", knots)}] points [{string.Join(", ", points)}] ids [{string.Join(", ", ids)}]");
        return Encoding.UTF8.GetBytes(text[..block.Index] + curve + text[(block.Index + block.Length)..]);

        static List<string> Parts(string list, string between) => [.. Regex.Split(list, between).Select(p => p.Trim())];
    }

    [GeneratedRegex(@"(?<head>dihedral\s+cv\s*\{\s*degree\s+\d+\s+)knots\s*\[(?<knots>[^\]]*)\]\s*points\s*\[(?<points>[^\]]*)\]\s*ids\s*\[(?<ids>[^\]]*)\]", RegexOptions.CultureInvariant)]
    private static partial Regex HeightCurve();
}
