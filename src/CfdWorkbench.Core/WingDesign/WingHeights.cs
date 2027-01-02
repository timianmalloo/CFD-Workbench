using System.Globalization;
using CfdWorkbench.Core.CfdRun;

namespace CfdWorkbench.Core.WingDesign;

public enum WingHeightKind { Point, Crest, Trough, Tip }

/// <summary>A length as a person states it: a share of the half span in percent, or millimetres.</summary>
public readonly record struct WingHeightLength(double Value, bool Mm)
{
    internal double Share(double halfSpan) => Mm ? Value / (1000 * halfSpan) : Value / 100;
    internal string Signed => Value == 0 ? "0" : string.Create(CultureInfo.InvariantCulture, $"{Value:+0.##;-0.##} {(Mm ? "mm" : "%")}");
    internal string Plain => string.Create(CultureInfo.InvariantCulture, $"{Value:0.##} {(Mm ? "mm" : "%")}");
}

/// <summary>One stated height of the leading edge over the root, and where along one half it stands.</summary>
/// <param name="FromTip">The place is counted from the tip inward.</param>
public sealed record WingHeightPoint(WingHeightKind Kind, WingHeightLength Place, WingHeightLength Height, bool FromTip = false)
{
    internal double Eta(double halfSpan) => Kind == WingHeightKind.Tip ? 1 : FromTip ? 1 - Place.Share(halfSpan) : Place.Share(halfSpan);
    internal string PlaceWords => Kind == WingHeightKind.Tip ? "at the tip" : $"at {Place.Plain}{(FromTip ? " from the tip" : "")}";
    internal string Words => Kind switch { WingHeightKind.Tip => $"tip {Height.Signed}", WingHeightKind.Crest => $"crest {Height.Signed} {PlaceWords}", WingHeightKind.Trough => $"trough {Height.Signed} {PlaceWords}", _ => $"{Height.Signed} {PlaceWords}" };
}

/// <summary>
/// The heights that a person states for a wing seen from the front (FR-369): where along the half span its crests and troughs stand, and how high.
/// The curve of the wing stays the only store of its shape; this holds what was asked for, builds the curve of it, and measures a wing against it.
/// </summary>
public sealed record WingHeightRequest
{
    public const string RefusalCode = "WING-HEIGHTS";
    /// <summary>How far a wing may stand from a stated height and place and still meet it, as shares of the half span. Ours, from the proposal of 1 January 2027.</summary>
    public const double HeightTolerance = 0.002, PlaceTolerance = 0.02;
    /// <summary>A curve has at most 16 control points: two for each place of a smooth one, three for each corner.</summary>
    public const int MostSmoothPlaces = 6, MostCorners = 4;
    /// <summary>Two places closer than this are one place of the curve. Each keeps its own requirement (<see cref="WingHeightCheck"/>).</summary>
    internal const double SamePlace = 0.005;
    /// <summary>A crest that stands out less than this is not told from the curve beside it: the tolerance and what rounding needs.</summary>
    private const double LeastCrest = HeightTolerance + 1e-5;
    /// <summary>The steepest slope that is drawn. Ours: the foil classes know no mesher above it.</summary>
    public const double SteepestDeg = FoilClassRule.MaxWingletAngleDeg;

    /// <summary>The stated places inside the half span in the order typed, and the tip last.</summary>
    public required IReadOnlyList<WingHeightPoint> Points { get; init; }
    /// <summary>Straight panels with a corner at each place, in place of a smooth curve.</summary>
    public bool Straight { get; init; }
    /// <summary>What was chosen for the person, or read in one of two ways.</summary>
    public IReadOnlyList<string> Notes { get; init; } = [];
    /// <summary>Words of a tip, a crest or a trough of which no height was read.</summary>
    public IReadOnlyList<string> NotRead { get; init; } = [];
    /// <summary>Why no wing is built of these words. Null when they are clear.</summary>
    public string? Problem { get; init; }

    /// <summary>The heights in these words, or null when they state none. The one reader is <see cref="WingHeightWords"/>.</summary>
    public static WingHeightRequest? In(string? words) => WingHeightWords.Read(words);

    /// <summary>The same where a wing is built: words that are not clear build none.</summary>
    public static WingHeightRequest? ToBuild(string? words) => In(words) is not { } read ? null : read.Problem is { } problem ? throw new ContractError(RefusalCode, problem) : read;

    /// <summary>What is said of the heights in these words before a wing is built: what was read, and what was not. Null when there is nothing to say.</summary>
    public static string? ReadingOf(string? words) => WingHeightWords.ReadAll(words)?.Reading;

    /// <summary>What was read, shown before a wing is built.</summary>
    public string Reading => Points.Count == 0 && Problem is null ? Unread.TrimStart() : Problem is not null ? "Heights not used: " + Problem // COPY-2990
        : $"Heights read: root 0, {string.Join(", ", Points.Select(p => p.Words))}. {(Straight ? "Straight panels with a corner at each place" : "A smooth curve, level at the root")}. They are heights of the leading edge over the root{(Points.All(p => p.Height.Mm && (p.Kind == WingHeightKind.Tip || p.Place.Mm)) ? "" : ", and % is of the half span")}.{(Points.Any(p => p.Height.Mm || p.Place.Mm && p.Kind != WingHeightKind.Tip) ? " Each wing names your mm as % of its own half span." : "")}{string.Concat(Notes.Select(n => " " + n))}{Unread}"; // COPY-2991

    private string Unread => NotRead.Count == 0 ? "" : $" Not read as a height: {string.Join("; ", NotRead.Select(w => $"\"{w}\""))}. State it as a number, for example: tip 0, or crest +3 % at 40 %."; // COPY-3018

    /// <summary>The points from root to tip for a wing of this half span in metres, as shares of it. Throws in words what cannot be built.</summary>
    internal IReadOnlyList<(double Eta, double Share, WingHeightPoint? Of)> At(double halfSpan)
    {
        static ContractError No(string why) => new(RefusalCode, why);
        string half = string.Create(CultureInfo.InvariantCulture, $"{1000 * halfSpan:0} mm");
        var all = new List<(double Eta, double Share, WingHeightPoint? Of)> { (0, 0, null) };
        foreach (var (eta, p) in Points.Select(p => (Eta: p.Eta(halfSpan), p)).OrderBy(p => p.Eta))
        {
            if (!(eta > 0 && eta < 1) && p.Kind != WingHeightKind.Tip)
                throw No(p.Place.Mm ? $"The place {p.Place.Plain} is not on this wing: one half is {half} long. State a place between the root and the tip." // COPY-2992
                    : $"The place {p.Place.Plain} is not between the root (0 %) and the tip (100 %). State it in % of the half span."); // COPY-2993
            double share = p.Height.Share(halfSpan);
            if (eta - all[^1].Eta < SamePlace)
            {
                if (Math.Abs(share - all[^1].Share) > 1e-9) throw No($"Two heights stand at one place: {(all[^1].Of?.Height.Signed is { } first ? first : "the root, which is always 0,")} and {p.Height.Signed} {p.PlaceWords}. State one of them."); // COPY-2994
                if (p.Kind is WingHeightKind.Crest or WingHeightKind.Trough && all.Count > 1) all[^1] = all[^1] with { Of = p };
                continue;
            }
            all.Add((eta, share, p));
        }
        if (all.Count - 2 > (Straight ? MostCorners : MostSmoothPlaces))
            throw No($"You state {all.Count - 2} places between root and tip. Workbench draws at most {(Straight ? $"{MostCorners} corners" : $"{MostSmoothPlaces} places")} on one half."); // COPY-2995
        for (int i = 1; i < all.Count - 1; i++)
        {
            bool over = all[i].Share > all[i - 1].Share && all[i].Share > all[i + 1].Share, under = all[i].Share < all[i - 1].Share && all[i].Share < all[i + 1].Share;
            if (all[i].Of is not { Kind: WingHeightKind.Crest or WingHeightKind.Trough } of) continue;
            bool crest = of.Kind == WingHeightKind.Crest;
            if (crest ? !over : !under)
                throw No($"You call {of.PlaceWords[3..]} a {(crest ? "crest" : "trough")} of {of.Height.Signed}, but a stated height beside it is not {(crest ? "lower" : "higher")}. Change one of the heights."); // COPY-2996
            if (Out(all, i) is var stands && stands < LeastCrest)
                throw No(string.Create(CultureInfo.InvariantCulture, $"The {(crest ? "crest" : "trough")} of {of.Height.Signed} {of.PlaceWords} stands only {100 * stands:0.##} % out of the heights beside it. Workbench cannot check less than {100 * HeightTolerance:0.#} %, which is our limit. State a larger one, or write the height without the word {(crest ? "crest" : "trough")}.")); // COPY-3059
        }
        var slopes = Slopes(all);
        for (int i = 1; i < all.Count; i++)
        {
            double run = all[i].Eta - all[i - 1].Eta, mean = (all[i].Share - all[i - 1].Share) / run;
            double most = Straight ? Math.Abs(mean) : Steepest(mean, slopes[i - 1], slopes[i]);
            double angle = Math.Atan(most) / PlacementRule.RadiansPerDegree;
            if (angle > SteepestDeg + 1e-9)
                throw No(string.Create(CultureInfo.InvariantCulture, $"From {Place(all[i - 1])} to {Place(all[i])} the wing would stand at {Math.Ceiling(10 * angle - 1e-6) / 10:0.#} degrees. Workbench draws at most {SteepestDeg:0}, which is our limit. Move the places apart or state smaller heights.")); // COPY-2997
        }
        return all;

        static string Place((double Eta, double Share, WingHeightPoint? Of) p) => p.Of is null ? "the root" : p.Of.Kind == WingHeightKind.Tip ? "the tip" : p.Of.PlaceWords[3..];
    }

    /// <summary>How far a crest or a trough stands out of the heights beside it, up to the next one that is as high or as deep: the smaller of both sides.</summary>
    internal static double Out(IReadOnlyList<(double Eta, double Share, WingHeightPoint? Of)> all, int i)
    {
        double sign = all[i].Share > all[i - 1].Share ? 1 : -1;
        double Side(IEnumerable<int> way) => way.TakeWhile(k => sign * all[k].Share < sign * all[i].Share).Select(k => sign * (all[i].Share - all[k].Share)).DefaultIfEmpty(0).Max();
        return Math.Min(Side(Enumerable.Range(1, i).Select(k => i - k)), Side(Enumerable.Range(i + 1, all.Count - i - 1)));
    }

    /// <summary>The steepest slope of a cubic between two places. The slope is a parabola, so it is greatest at an end or at its vertex: nothing is sampled.</summary>
    private static double Steepest(double mean, double from, double to)
    {
        double bend = 3 * (from + to - 2 * mean), vertex = bend == 0 ? 0 : (2 * from + to - 3 * mean) / bend, most = Math.Max(Math.Abs(from), Math.Abs(to));
        return vertex is > 0 and < 1 ? Math.Max(most, Math.Abs(SlopeAt(mean, from, to, vertex))) : most;
    }

    private static double SlopeAt(double mean, double from, double to, double t) => 6 * t * (1 - t) * mean + (1 - t) * (1 - 3 * t) * from + t * (3 * t - 2) * to;

    /// <summary>
    /// The slopes of the smooth curve at the places: level at the root and at every crest and trough, and between rising or falling places the
    /// harmonic mean of both sides, which leaves no bump of its own (Fritsch and Carlson). The tip ends without bending.
    /// </summary>
    private static double[] Slopes(IReadOnlyList<(double Eta, double Share, WingHeightPoint? Of)> all)
    {
        double[] run = [.. all.Zip(all.Skip(1), (a, b) => b.Eta - a.Eta)], mean = [.. all.Zip(all.Skip(1), (a, b) => (b.Share - a.Share) / (b.Eta - a.Eta))];
        var slopes = new double[all.Count];
        for (int i = 1; i < all.Count - 1; i++)
            slopes[i] = mean[i - 1] * mean[i] <= 0 ? 0 : 3 * (run[i - 1] + run[i]) / ((2 * run[i] + run[i - 1]) / mean[i - 1] + (run[i] + 2 * run[i - 1]) / mean[i]);
        slopes[^1] = 1.5 * mean[^1] - 0.5 * slopes[^2];
        // A tip that would turn back over its own height is level instead.
        if (slopes[^1] * mean[^1] < 0) slopes[^1] = 0;
        return slopes;
    }

    /// <summary>The height curve of a wing of this half span, in its unit. A place has its knot twice, and the curve keeps its direction there; three times, and it is a corner.</summary>
    internal (double[] Knots, double[] X, double[] Height) Channel(double halfSpan)
    {
        var all = At(halfSpan);
        var slopes = Slopes(all);
        double[] knots = [0, 0, 0, 0, .. all.Skip(1).SkipLast(1).SelectMany(p => Enumerable.Repeat(p.Eta, Straight ? 3 : 2)), 1, 1, 1, 1];
        var heights = new List<double> { 0 };
        for (int i = 1; i < all.Count; i++)
        {
            var (a, b) = (all[i - 1], all[i]);
            double third = (b.Eta - a.Eta) / 3, mean = (b.Share - a.Share) / (b.Eta - a.Eta);
            heights.Add(a.Share + third * (Straight ? mean : slopes[i - 1]));
            heights.Add(b.Share - third * (Straight ? mean : slopes[i]));
            if (Straight || i == all.Count - 1) heights.Add(b.Share);
        }
        return (knots, [.. Enumerable.Range(0, heights.Count).Select(i => (knots[i + 1] + knots[i + 2] + knots[i + 3]) / 3)], [.. heights.Select(h => h * halfSpan)]);
    }

    /// <summary>The angle from the root straight to the tip, as every arch angle is meant.</summary>
    public double AngleDeg(double halfSpan) => Math.Round(Math.Atan(Points[^1].Height.Share(halfSpan)) / PlacementRule.RadiansPerDegree, 1);
}

/// <summary>A stated height beside the one that a wing has, both as shares of its half span.</summary>
/// <param name="Lacks">"crest" or "trough" when that was asked for and the wing has none: then the height is the one at the stated place.</param>
public sealed record WingHeightFound(WingHeightPoint Asked, double AskedShare, double AskedEta, double GotShare, double GotEta, string? Lacks = null)
{
    public bool Met => Lacks is null && Math.Abs(GotShare - AskedShare) <= WingHeightRequest.HeightTolerance + 1e-9 && Math.Abs(GotEta - AskedEta) <= WingHeightRequest.PlaceTolerance + 1e-9;
}

/// <summary>The heights of a wing against the stated ones, measured on its bytes, whatever made them: a recipe, a council or a person.</summary>
public sealed record WingHeightCheck(IReadOnlyList<WingHeightFound> Points, IReadOnlyList<(double Eta, double Share)> NotAskedFor, double HalfSpanMm)
{
    /// <summary>The stretches that were to be straight panels and are none.</summary>
    public IReadOnlyList<(double From, double To)> Bent { get; init; } = [];
    /// <summary>The corners of a wing that was to be a smooth curve.</summary>
    public IReadOnlyList<double> Corners { get; init; } = [];
    public bool Met => NotAskedFor.Count == 0 && Bent.Count == 0 && Corners.Count == 0 && Points.All(p => p.Met);

    public static WingHeightCheck Of(WingHeightRequest asked, byte[] source)
    {
        var wing = FoilSource.Parse(source).Definition is { Kind: "foil" } drawn ? drawn : throw new ContractError("DSL-PATCH");
        var curve = wing.Curves["dihedral"];
        double root = WingEstimates.OrdinateAt(curve, 0);
        double Height(double eta) => WingEstimates.OrdinateAt(curve, eta) / wing.HalfSpan - root / wing.HalfSpan;
        var all = asked.At(wing.HalfSpan);
        var stated = asked.Points.Select(p => (Of: p, Eta: p.Eta(wing.HalfSpan))).OrderBy(p => p.Eta).ToList();
        // A corner can stand between two steps of a grid, so the knots and the stated places are looked at too.
        double[] etas = [.. Enumerable.Range(0, 1001).Select(i => i / 1000.0).Concat(stated.Select(p => p.Eta)).Concat(curve.Knots).Where(e => e is >= 0 and <= 1).Distinct().Order()], heights = [.. etas.Select(Height)];
        var turns = Turns(etas, heights);
        var points = new List<WingHeightFound>();
        var turnOf = new Dictionary<int, (double Eta, double Share)?>();
        foreach (var (of, eta) in stated)
        {
            int i = Enumerable.Range(1, all.Count - 1).MinBy(k => Math.Abs(all[k].Eta - eta));
            double share = of.Height.Share(wing.HalfSpan), there = Height(eta);
            bool inside = i < all.Count - 1, over = inside && all[i].Share > all[i - 1].Share && all[i].Share > all[i + 1].Share, under = inside && all[i].Share < all[i - 1].Share && all[i].Share < all[i + 1].Share;
            // A wave smaller than the tolerance is no crest that could be found: its height is measured where it was stated.
            if (!over && !under || WingHeightRequest.Out(all, i) <= WingHeightRequest.HeightTolerance + 1e-5) { points.Add(new(of, share, eta, there, eta)); continue; }
            if (!turnOf.TryGetValue(i, out var turn))
            {
                int nearest = Enumerable.Range(0, turns.Count).Where(k => turns[k].Crest == over).OrderBy(k => Math.Abs(turns[k].Eta - all[i].Eta)).FirstOrDefault(-1);
                turnOf[i] = turn = nearest < 0 ? null : (turns[nearest].Eta, turns[nearest].Share);
                if (nearest >= 0) turns.RemoveAt(nearest);
            }
            points.Add(turn is { } got ? new(of, share, eta, got.Share, got.Eta) : new(of, share, eta, there, eta, over ? "crest" : "trough"));
        }
        // A level stretch between two stated places is no crest beside them.
        bool Joined((double Eta, double Share, bool Crest) turn) => points.Any(p => Enumerable.Range(0, etas.Length).Where(i => etas[i] >= Math.Min(p.GotEta, turn.Eta) - 1e-9 && etas[i] <= Math.Max(p.GotEta, turn.Eta) + 1e-9)
            .All(i => Math.Abs(heights[i] - turn.Share) <= WingHeightRequest.HeightTolerance / 2));
        return new(points, [.. turns.Where(t => !Joined(t)).Select(t => (t.Eta, t.Share))], 1000 * wing.HalfSpan)
        {
            Bent = asked.Straight ? BentOf(all, Height) : [],
            Corners = asked.Straight ? [] : CornersOf(curve, Height)
        };
    }

    /// <summary>
    /// The stretches between two stated places that are no straight line. Their slope is looked at, since a smooth curve between low heights never
    /// stands a tolerance beside the line. It may change by a tenth of the steepest panel, which is our limit; next to a corner nothing is asked.
    /// </summary>
    private static (double From, double To)[] BentOf(IReadOnlyList<(double Eta, double Share, WingHeightPoint? Of)> all, Func<double, double> height)
    {
        const int Parts = 20;
        double steepest = Enumerable.Range(1, all.Count - 1).Max(i => Math.Abs((all[i].Share - all[i - 1].Share) / (all[i].Eta - all[i - 1].Eta))), most = steepest > 0 ? 0.1 * steepest : WingHeightRequest.HeightTolerance;
        return [.. Enumerable.Range(1, all.Count - 1).Where(i =>
        {
            double run = all[i].Eta - all[i - 1].Eta, beside = Math.Min(WingHeightRequest.PlaceTolerance, run / 4), from = all[i - 1].Eta + beside, part = (run - 2 * beside) / Parts;
            double mean = (height(from + Parts * part) - height(from)) / (Parts * part);
            return Enumerable.Range(0, Parts).Any(k => Math.Abs((height(from + (k + 1) * part) - height(from + k * part)) / part - mean) > most);
        }).Select(i => (all[i - 1].Eta, all[i].Eta))];
    }

    /// <summary>The corners of a curve: a knot that stands as often as the degree, with another slope on each side.</summary>
    private static double[] CornersOf(Curve curve, Func<double, double> height) => [.. curve.Knots.Where(k => k is > 0 and < 1).GroupBy(k => k).Where(g => g.Count() >= curve.Degree).Select(g => g.Key)
        .Where(at => Math.Abs((height(Math.Min(1, at + 1e-5)) - 2 * height(at) + height(Math.Max(0, at - 1e-5))) / 1e-5) > 0.01)];

    /// <summary>The crests and troughs inside the half span. One that stands less than the tolerance out of its neighbours is none.</summary>
    private static List<(double Eta, double Share, bool Crest)> Turns(double[] etas, double[] heights)
    {
        var turns = new List<(double Eta, double Share, bool Crest)>();
        int high = 0, low = 0;
        bool? rising = null;
        void Turn(int at, bool crest) { if (at > 0) turns.Add((Middle(etas, heights, at), heights[at], crest)); }
        for (int i = 1; i < heights.Length; i++)
        {
            if (heights[i] > heights[high]) high = i;
            if (heights[i] < heights[low]) low = i;
            if (rising != false && heights[i] < heights[high] - WingHeightRequest.HeightTolerance) { Turn(high, true); (rising, low) = (false, i); }
            else if (rising != true && heights[i] > heights[low] + WingHeightRequest.HeightTolerance) { Turn(low, false); (rising, high) = (true, i); }
        }
        return turns;
    }

    /// <summary>The middle of a stretch of one height: a level crest stands at its middle.</summary>
    private static double Middle(double[] etas, double[] heights, int first)
    {
        int last = first;
        while (last + 1 < heights.Length && Math.Abs(heights[last + 1] - heights[first]) < 1e-9) last++;
        return (etas[first] + etas[last]) / 2;
    }

    private string Percent(double share) => string.Create(CultureInfo.InvariantCulture, $"{100 * share:+0.0#;-0.0#;0.0} %");
    private string Mm(double share) => string.Create(CultureInfo.InvariantCulture, $"{share * HalfSpanMm:+0.0;-0.0;0.0} mm");
    /// <summary>Percent of the half span first and the millimetres beside it, whatever unit the person wrote (Ruling 444 D4).</summary>
    private string High(double share) => $"{Percent(share)} ({Mm(share)})";
    private string Where(double eta) => string.Create(CultureInfo.InvariantCulture, $" at {100 * eta:0.#} % ({eta * HalfSpanMm:0} mm)");

    private string One(WingHeightFound p) => (p.Asked.Kind == WingHeightKind.Tip ? $"asked {High(p.AskedShare)} at the tip, got {High(p.GotShare)}" : $"asked {High(p.AskedShare)}{Where(p.AskedEta)}, got {High(p.GotShare)}{Where(p.GotEta)}")
        + (p.Lacks is null ? "" : $", and it has no {p.Lacks}");

    /// <summary>What the wing has beside the stated heights, each in one sentence.</summary>
    private IEnumerable<string> Extras()
    {
        static string Places(IEnumerable<double> etas) => string.Join(" and ", etas.Select(e => string.Create(CultureInfo.InvariantCulture, $"{100 * e:0.#} %")));
        if (NotAskedFor.Count > 0) yield return $"It also turns at {string.Join(" and ", NotAskedFor.Select(t => string.Create(CultureInfo.InvariantCulture, $"{100 * t.Eta:0.#} % ({Percent(t.Share)}, {Mm(t.Share)})")))}, which you did not ask for.";
        foreach (var (from, to) in Bent) yield return $"It is no straight panel from {Places([from])} to {Places([to])}."; // COPY-3060
        if (Corners.Count > 0) yield return $"It has a corner at {Places(Corners)}, and a smooth curve was read."; // COPY-3061
    }

    /// <summary>One sentence for each wing: what was asked for and what it has.</summary>
    public string Words => $"Your heights are {(Met ? "met" : "missed")}: {string.Join("; ", Points.Select(p => One(p) + (p.Met ? "" : ": missed")))}.{string.Concat(Extras().Select(e => " " + e))} A miss is more than 0.2 % in height or 2 % in place, which is our limit."; // COPY-2998

    /// <summary>
    /// The stated heights that this wing misses, each in words; empty when it holds them all or the words state none. The one answer for everything
    /// that offers, repairs or applies a wing for a person: stated heights are a stated limit like a size.
    /// </summary>
    public static IReadOnlyList<string> Misses(string? words, byte[] source)
    {
        if (WingHeightRequest.In(words) is not { } asked) return [];
        if (asked.Problem is not null) return [asked.Reading];
        if (FoilSource.Parse(source).Definition is not { Kind: "foil" }) return [];
        try { var check = Of(asked, source); return [.. check.Points.Where(p => !p.Met).Select(check.One), .. check.Extras()]; }
        catch (ContractError error) when (error.Code == WingHeightRequest.RefusalCode) { return [CannotStand(error)]; }
    }

    private static string CannotStand(ContractError error) => $"Your heights cannot stand on this wing. {error.Reason}"; // COPY-2999

    /// <summary>What a card or a command line says of this wing. Null when the words state no height, and for bytes that are no wing: the geometry check names their fault.</summary>
    public static string? Line(string? words, byte[] source)
    {
        if (WingHeightRequest.In(words) is not { } asked) return null;
        if (asked.Problem is not null) return asked.Reading;
        if (FoilSource.Parse(source).Definition is not { Kind: "foil" }) return null;
        try { return Of(asked, source).Words; }
        catch (ContractError error) when (error.Code == WingHeightRequest.RefusalCode) { return CannotStand(error); }
    }
}
