using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using CfdWorkbench.Core;

namespace CfdWorkbench.Core.Tests;

/// <summary>
/// The permanent family of drawable wings that every change of the wing mesher is measured on (Ruling 439 D5, MS r5). Twelve wings are files
/// under WingFamily/; the others are drawn here from the example wing and a few lengths, so that a wing is its row and nothing else.
/// docs/proof/wing-family/README.md says why each group is there and holds the table of results.
/// </summary>
internal static class WingFamily
{
    internal sealed record Wing(string Group, string Name, Func<byte[]> Source);

    /// <summary>Lengths in mm, angles in degrees, the crest and the droop in percent of the half span (up is positive).</summary>
    internal sealed record Drawing
    {
        public double HalfSpan { get; init; } = 450;
        public double Root { get; init; } = 120;
        public double Tip { get; init; } = 72;
        /// <summary>The tip's leading edge aft of the root's.</summary>
        public double Sweep { get; init; } = 40;
        public double Droop { get; init; } = 2;
        public double Crest { get; init; }
        public double Twist { get; init; } = -2;
        public double Thickness { get; init; } = 0.12;
        public double LeadingRadius { get; init; }
        public double TrailingRadius { get; init; }
        /// <summary>The rounded cap's ratio; none is an open, flat tip.</summary>
        public double? Cap { get; init; }
        /// <summary>The angle of the last 6 % of the half span, down where negative.</summary>
        public double Winglet { get; init; }
        /// <summary>The slope dx/dy of the leading edge over the last 15 % of the half span, and of the trailing edge (forward).</summary>
        public double? LeadingTurn { get; init; }
        public double? TrailingTurn { get; init; }
    }

    internal const int SurveySeed = 82, HeldBackSeed = 5077;

    private static readonly double[] Even = [0, 0.1, 0.3, 0.5, 0.7, 0.9, 1];
    private static readonly double[] TurnEtas = [0, 0.1, 0.4, 0.7, 0.8, 0.85, 0.9, 0.95, 1];
    private static readonly double[] BendEtas = [0, 0.1, 0.4, 0.7, 0.88, 0.92, 0.94, 0.96, 0.98, 1];

    /// <summary>The wings whose results are in the table. The held-back ones are not among them.</summary>
    internal static IReadOnlyList<Wing> All() =>
    [
        .. new[] { "Tapered", "Elliptical", "Bell", "ReflexHighAspect", "LowSweepHighCamber", "SweptInflectedSurf", "StraightMedian", "MoustacheSurf" }
            .Select(n => Stored("recipe", "recipe-" + n)),
        .. Survey(),
        Stored("hard", "hard-r37"), Stored("hard", "hard-FOIL1"),
        new("hard", "hard-example", Example), new("hard", "hard-tapered", () => SurveyWing(200, 100, 60, 0, 0.12)),
        Stored("closing", "closing-sheared-ellipse"), Stored("closing", "closing-sheared-ellipse-gull5"),
        .. Sweeps(), .. Winglets(), .. Thresholds()
    ];

    private static IEnumerable<Wing> Sweeps()
    {
        var b = new Drawing();
        yield return Drawn("base", "base", b);
        foreach (double v in new[] { 300.0, 375, 600, 750 }) yield return Drawn("span", Name("span", v), b with { HalfSpan = v });
        foreach (double v in new[] { 30.0, 44, 54, 120 }) yield return Drawn("taper", Name("tip", v), b with { Tip = v });
        foreach (double v in new[] { 0.0, 80, 120, 160 }) yield return Drawn("sweep", Name("sweep", v), b with { Sweep = v });
        foreach (double v in new[] { 2.0, -5, -8 }) yield return Drawn("twist", Name("twist", v), b with { Twist = v });
        foreach (double v in new[] { 7.0, 9, 15, 18 }) yield return Drawn("thickness", Name("thickness", v), b with { Thickness = v / 100 });
        foreach (double v in new[] { 2.0, 5, 8 }) yield return Drawn("crest", Name("crest", v), b with { Crest = v, Droop = 8 });
        foreach (double v in new[] { 2.0, 5, 10, 20 }) yield return Drawn("tip-radius", Name("radius", v), b with { LeadingRadius = v, TrailingRadius = v / 2 });
        foreach (double v in new[] { 0.25, 1, 2 }) yield return Drawn("cap", Name("cap", v), b with { Cap = v });
    }

    private static IEnumerable<Wing> Winglets() =>
        new[] { -45.0, -70, 45, 70 }.Select(v => Drawn("winglet", Name("winglet", v), new Drawing { Winglet = v, Droop = 0 }));

    /// <summary>Both sides of each place where the mesher changes its method: a tip chord of 48 mm, and an outline slope of 0.55 near the tip.</summary>
    private static IEnumerable<Wing> Thresholds()
    {
        foreach (double tc in new[] { 9.0, 14 })
            foreach (double tip in new[] { 47.9, 48.1 })
                yield return Drawn("threshold-chord", Name("chord", tip) + Name("-t", tc), new Drawing { Root = 110, Tip = tip, Sweep = 30, Thickness = tc / 100 });
        foreach (double slope in new[] { 0.545, 0.555 })
        {
            yield return Drawn("threshold-slope", Name("slope-le", slope), new Drawing { Root = 150, Tip = 100, Sweep = 20, LeadingTurn = slope });
            yield return Drawn("threshold-slope", Name("slope-te", slope), new Drawing { Root = 150, Tip = 120, Sweep = 20, TrailingTurn = slope });
        }
    }

    /// <summary>
    /// The 32 wings of the survey (StructuredWingMeshTests.Survey, FR-083), drawn by the same draws in the same order. That they are the same
    /// wings shows in the counts: 28 pass the mesh limits at 1.40 um and 20 at 1.15 um, as that table says.
    /// </summary>
    private static IEnumerable<Wing> Survey()
    {
        var random = new Random(SurveySeed);
        double U(double lo, double hi, double step) => Math.Round((lo + (hi - lo) * random.NextDouble()) / step) * step;
        for (int n = 0, tries = 0; n < 32 && tries < 640; tries++)
        {
            double root = U(100, 200, 0.1), tip = U(50, Math.Min(120, root), 0.1), sweep = U(0, 80, 0.1), dihedral = U(-25, 0, 0.1), tc = U(0.09, 0.15, 0.001);
            byte[] source = SurveyWing(root, tip, sweep, dihedral, tc);
            if (!Certified(source)) continue;
            n++;
            yield return new Wing("survey", FormattableString.Invariant($"survey-w{n:00}"), () => source);
        }
    }

    /// <summary>
    /// HELD BACK. Twelve wings that mix every length at once. They are drawn so that a remedy can be judged on wings it was not tuned on.
    /// Nobody meshes them, or reads a result of them, while a remedy is being chosen; the runner refuses them by name. The Coordinator opens
    /// them once a remedy is final (run.sh with the name held-back-open), and a set that was opened is spent: the next one takes a new seed.
    /// </summary>
    internal static IReadOnlyList<Wing> HeldBack()
    {
        var random = new Random(HeldBackSeed);
        double U(double lo, double hi) => Math.Round(lo + (hi - lo) * random.NextDouble(), 2);
        var wings = new List<Wing>();
        for (int tries = 0; wings.Count < 12 && tries < 240; tries++)
        {
            double root = U(90, 180), radius = U(-8, 12), cap = U(-1, 1);
            var drawing = new Drawing
            {
                Root = root, Tip = Math.Round(root * U(0.25, 0.9), 2), HalfSpan = U(300, 700), Sweep = U(0, 120), Droop = U(-2, 10), Crest = Math.Max(0, U(-5, 6)),
                Twist = U(-6, 2), Thickness = Math.Round(U(7, 16) / 100, 4), LeadingRadius = Math.Max(0, radius), TrailingRadius = Math.Max(0, radius / 2),
                Cap = cap > 0 ? 0.25 + cap : null
            };
            byte[] source;
            // A radius that does not fit its tip is refused while it is written; another wing is drawn.
            try { source = Draw(drawing); } catch (ContractError) { continue; }
            if (!Certified(source)) continue;
            wings.Add(new Wing("held-back", FormattableString.Invariant($"held-{wings.Count + 1:00}"), () => source));
        }
        return wings;
    }

    internal static bool Certified(byte[] source) => Geometry.Assess(FoilSource.Parse(source)).Status == GeometryStatus.Certified;

    /// <summary>The largest outline slope |dx/dy| near the tip, sampled where the mesher samples it to choose its method.</summary>
    internal static double TipSlope(byte[] source)
    {
        double[] etas = [0.90, 0.93, 0.955, 0.975, 0.985, 0.992, 0.996, 0.9985, 1.0];
        double half = Placement.TipOf(source).HalfSpanMeters;
        var s = Placement.PlacedSections(source, etas, [0.0, 1.0]);
        return Enumerable.Range(1, etas.Length - 1).Select(i => Math.Max(Math.Abs(s[i].Upper[0].X - s[i - 1].Upper[0].X), Math.Abs(s[i].Upper[^1].X - s[i - 1].Upper[^1].X))
            / ((etas[i] - etas[i - 1]) * half)).Aggregate(Math.Max);
    }

    private static string Name(string what, double value) => what + value.ToString("0.###", CultureInfo.InvariantCulture);

    private static Wing Drawn(string group, string name, Drawing drawing) => new(group, name, () => Draw(drawing));

    private static Wing Stored(string group, string name) => new(group, name, () => File.ReadAllBytes(
        Path.Combine(PlacementTests.RepoRoot(), "tests", "CfdWorkbench.Core.Tests", "WingFamily", name + ".foil")));

    private static byte[] Example() => File.ReadAllBytes(Path.Combine(PlacementTests.RepoRoot(), "src", "CfdWorkbench.Desktop", "Assets", "example.foil"));

    /// <summary>The survey's own wing: the example's span, twist and section, with the first two control points level.</summary>
    private static byte[] SurveyWing(double root, double tip, double sweep, double dihedral, double thickness) =>
        Draw(new Drawing { Root = root, Tip = tip, Sweep = sweep, Droop = -dihedral / 4.5, Thickness = thickness });

    internal static byte[] Draw(Drawing d)
    {
        // The first two control points hold the root's value: the product refuses a kink there.
        static double Share(double e) => Math.Max(0, (e - 0.1) / 0.9);
        const double TurnFrom = 0.85, BendFrom = 0.94;
        string text = Encoding.UTF8.GetString(Example()).Replace("half_span 450 mm", FormattableString.Invariant($"half_span {d.HalfSpan:0.####} mm"), StringComparison.Ordinal);
        double Turn(double e) => Math.Max(0, e - TurnFrom) * d.HalfSpan;
        bool turned = d.LeadingTurn is not null || d.TrailingTurn is not null;
        double[] rail = turned ? TurnEtas : Even;
        double Leading(double e) => d.LeadingTurn is { } s ? d.Sweep * Share(Math.Min(e, TurnFrom)) + s * Turn(e) : d.Sweep * Share(e);
        double Trailing(double e) => d.TrailingTurn is { } s
            ? d.Root + (d.Sweep + d.Tip - d.Root) * Share(Math.Min(e, TurnFrom)) - s * Turn(e)
            : d.Root + (d.Sweep + d.Tip - d.Root) * Share(e);
        text = Curve(text, "leading cv", rail, Leading);
        text = Curve(text, "trailing cv", rail, Trailing);
        text = Curve(text, "thickness cv", Even, _ => d.Thickness);
        if (d.Twist != -2) text = Curve(text, "twist cv", Even, e => d.Twist * Share(e));
        double percent = d.HalfSpan / 100;
        // The curve stays under its control points. With a tip 8 % down this height gives a crest within 0.1 % of the half span of the one asked for.
        double top = 0.8 + 1.26 * d.Crest;
        text = d.Winglet != 0
            ? Curve(text, "dihedral cv", BendEtas, e => Math.Max(0, e - BendFrom) * d.HalfSpan * Math.Tan(d.Winglet * Math.PI / 180))
            : d.Crest == 0
                ? Curve(text, "dihedral cv", Even, e => -d.Droop * percent * Share(e))
                : Curve(text, "dihedral cv", Even, e => percent * (e <= 0.1 ? 0 : e <= 0.3 ? top : top - (top + d.Droop) * (e - 0.3) / 0.7));
        byte[] source = Encoding.UTF8.GetBytes(text);
        if (d.LeadingRadius > 0 || d.TrailingRadius > 0) source = FoilSource.PatchCorners(source, new TipCorners(d.LeadingRadius / 1000, d.TrailingRadius / 1000, false));
        return d.Cap is { } cap ? FoilSource.PatchTipCap(source, "rounded", cap) : source;
    }

    /// <summary>Replaces one degree-3 curve. The example's own places keep its knots; other places take the averages of their neighbours.</summary>
    private static string Curve(string text, string name, double[] etas, Func<double, double> value)
    {
        string N(double v) => v.ToString("0.####", CultureInfo.InvariantCulture);
        string points = "points [" + string.Join(", ", etas.Select(e => $"({N(e)}, {N(value(e))})")) + "]";
        var curve = new Regex(Regex.Escape(name) + @" \{ degree 3 knots \[(?<knots>[^\]]*)\] points \[[^\]]*\] ids \[(?<ids>[^\]]*)\]");
        var held = curve.Match(text);
        if (!held.Success) throw new InvalidOperationException($"the example wing has no '{name}'");
        string knots = held.Groups["knots"].Value, ids = held.Groups["ids"].Value;
        if (!ReferenceEquals(etas, Even))
        {
            knots = string.Join(", ", ["0", "0", "0", "0", .. Enumerable.Range(1, etas.Length - 4).Select(i => N((etas[i] + etas[i + 1] + etas[i + 2]) / 3)), "1", "1", "1", "1"]);
            ids = string.Join(", ", etas.Select((_, i) => $"\"cv-{i}\""));
        }
        return text[..held.Index] + $"{name} {{ degree 3 knots [{knots}] {points} ids [{ids}]" + text[(held.Index + held.Length)..];
    }
}
