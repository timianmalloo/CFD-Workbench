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
    /// <summary>Two places closer than this are one place.</summary>
    private const double SamePlace = 0.005;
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
        : $"Heights read: root 0, {string.Join(", ", Points.Select(p => p.Words))}. {(Straight ? "Straight panels with a corner at each place" : "A smooth curve, level at the root")}. They are heights of the leading edge over the root{(Points.All(p => p.Height.Mm && (p.Kind == WingHeightKind.Tip || p.Place.Mm)) ? "" : ", and % is of the half span")}.{string.Concat(Notes.Select(n => " " + n))}{Unread}"; // COPY-2991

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
                continue;
            }
            all.Add((eta, share, p));
        }
        if (all.Count - 2 > (Straight ? MostCorners : MostSmoothPlaces))
            throw No($"You state {all.Count - 2} places between root and tip. Workbench draws at most {(Straight ? $"{MostCorners} corners" : $"{MostSmoothPlaces} places")} on one half."); // COPY-2995
        for (int i = 1; i < all.Count - 1; i++)
        {
            bool over = all[i].Share > all[i - 1].Share && all[i].Share > all[i + 1].Share, under = all[i].Share < all[i - 1].Share && all[i].Share < all[i + 1].Share;
            if (all[i].Of is { Kind: WingHeightKind.Crest } crest && !over || all[i].Of is { Kind: WingHeightKind.Trough } && !under)
                throw No($"You call {all[i].Of!.PlaceWords[3..]} a {(all[i].Of!.Kind == WingHeightKind.Crest ? "crest" : "trough")} of {all[i].Of!.Height.Signed}, but a stated height beside it is not {(all[i].Of!.Kind == WingHeightKind.Crest ? "lower" : "higher")}. Change one of the heights."); // COPY-2996
        }
        var slopes = Slopes(all);
        for (int i = 1; i < all.Count; i++)
        {
            double run = all[i].Eta - all[i - 1].Eta, mean = (all[i].Share - all[i - 1].Share) / run;
            // A cubic between two places: its slope is greatest at an end or half-way.
            double most = Straight ? Math.Abs(mean) : Enumerable.Range(0, 21).Max(k => Math.Abs(SlopeAt(mean, slopes[i - 1], slopes[i], k / 20.0)));
            double angle = Math.Atan(most) / PlacementRule.RadiansPerDegree;
            if (angle > SteepestDeg + 1e-9)
                throw No(string.Create(CultureInfo.InvariantCulture, $"From {Place(all[i - 1])} to {Place(all[i])} the wing would stand at {angle:0} degrees. Workbench draws at most {SteepestDeg:0}, which is our limit. Move the places apart or state smaller heights.")); // COPY-2997
        }
        return all;

        static string Place((double Eta, double Share, WingHeightPoint? Of) p) => p.Of is null ? "the root" : p.Of.Kind == WingHeightKind.Tip ? "the tip" : p.Of.PlaceWords[3..];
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
    public bool Met => NotAskedFor.Count == 0 && Points.All(p => p.Met);

    public static WingHeightCheck Of(WingHeightRequest asked, byte[] source)
    {
        var wing = FoilSource.Parse(source).Definition is { Kind: "foil" } drawn ? drawn : throw new ContractError("DSL-PATCH");
        const int Steps = 1000;
        double[] heights = [.. Enumerable.Range(0, Steps + 1).Select(i => WingEstimates.OrdinateAt(wing.Curves["dihedral"], i / (double)Steps) / wing.HalfSpan)];
        for (int i = Steps; i >= 0; i--) heights[i] -= heights[0];
        var turns = Turns(heights).Select(t => (Eta: t.Index / (double)Steps, Share: heights[t.Index], t.Crest)).ToList();
        var points = new List<WingHeightFound>();
        var all = asked.At(wing.HalfSpan);
        for (int i = 1; i < all.Count; i++)
        {
            var (eta, share, of) = all[i];
            bool inside = i < all.Count - 1, crest = inside && share > all[i - 1].Share && share > all[i + 1].Share, trough = inside && share < all[i - 1].Share && share < all[i + 1].Share;
            double there = heights[(int)Math.Round(eta * Steps)];
            if (!crest && !trough) { points.Add(new(of!, share, eta, there, eta)); continue; }
            int nearest = Enumerable.Range(0, turns.Count).Where(k => turns[k].Crest == crest).OrderBy(k => Math.Abs(turns[k].Eta - eta)).FirstOrDefault(-1);
            points.Add(nearest < 0 ? new(of!, share, eta, there, eta, crest ? "crest" : "trough") : new(of!, share, eta, turns[nearest].Share, turns[nearest].Eta));
            if (nearest >= 0) turns.RemoveAt(nearest);
        }
        // A level stretch between two stated places is no crest beside them.
        bool Joined((double Eta, double Share, bool Crest) turn) => points.Any(p => Enumerable.Range(0, Steps + 1).Where(i => i >= Steps * Math.Min(p.GotEta, turn.Eta) - 1e-6 && i <= Steps * Math.Max(p.GotEta, turn.Eta) + 1e-6)
            .All(i => Math.Abs(heights[i] - turn.Share) <= WingHeightRequest.HeightTolerance / 2));
        return new(points, [.. turns.Where(t => !Joined(t)).Select(t => (t.Eta, t.Share))], 1000 * wing.HalfSpan);
    }

    /// <summary>The crests and troughs inside the half span. One that stands less than the tolerance out of its neighbours is none.</summary>
    private static List<(int Index, bool Crest)> Turns(double[] heights)
    {
        var turns = new List<(int Index, bool Crest)>();
        int high = 0, low = 0;
        bool? rising = null;
        for (int i = 1; i < heights.Length; i++)
        {
            if (heights[i] > heights[high]) high = i;
            if (heights[i] < heights[low]) low = i;
            if (rising != false && heights[i] < heights[high] - WingHeightRequest.HeightTolerance) { if (high > 0) turns.Add((Middle(heights, high), true)); (rising, low) = (false, i); }
            else if (rising != true && heights[i] > heights[low] + WingHeightRequest.HeightTolerance) { if (low > 0) turns.Add((Middle(heights, low), false)); (rising, high) = (true, i); }
        }
        return turns;
    }

    /// <summary>The middle of a stretch of one height: a level crest stands at its middle.</summary>
    private static int Middle(double[] heights, int first)
    {
        int last = first;
        while (last + 1 < heights.Length && Math.Abs(heights[last + 1] - heights[first]) < 1e-9) last++;
        return first == 0 ? 0 : (first + last) / 2;
    }

    /// <summary>One sentence for each wing: what was asked for and what it has.</summary>
    public string Words
    {
        get
        {
            string Percent(double share) => string.Create(CultureInfo.InvariantCulture, $"{100 * share:+0.0;-0.0;0.0} %");
            string One(WingHeightFound p)
            {
                bool tip = p.Asked.Kind == WingHeightKind.Tip;
                // In the unit of the person, and a length has its percent behind it.
                string High(double share) => p.Asked.Height.Mm ? string.Create(CultureInfo.InvariantCulture, $"{share * HalfSpanMm:+0.0;-0.0;0.0} mm") : Percent(share);
                string Where(double eta) => string.Create(CultureInfo.InvariantCulture, $" at {(p.Asked.Place.Mm ? eta * HalfSpanMm : 100 * eta):0.#} {(p.Asked.Place.Mm ? "mm" : "%")}");
                string asked = tip ? $"asked {High(p.AskedShare)} at the tip, got {High(p.GotShare)}" : $"asked {High(p.AskedShare)}{Where(p.AskedEta)}, got {High(p.GotShare)}{Where(p.GotEta)}";
                string percent = p.Asked.Height.Mm || p.Asked.Place.Mm ? string.Create(CultureInfo.InvariantCulture, $" ({Percent(p.GotShare)}{(tip ? "" : $" at {100 * p.GotEta:0.#} %")})") : "";
                return asked + percent + (p.Lacks is null ? "" : $", and it has no {p.Lacks}") + (p.Met ? "" : ": missed");
            }
            string extra = NotAskedFor.Count == 0 ? "" : $" It also turns at {string.Join(" and ", NotAskedFor.Select(t => string.Create(CultureInfo.InvariantCulture, $"{100 * t.Eta:0.#} % ({Percent(t.Share)})")))}, which you did not ask for.";
            return $"Your heights are {(Met ? "met" : "missed")}: {string.Join("; ", Points.Select(One))}.{extra} A miss is more than 0.2 % in height or 2 % in place, which is our limit."; // COPY-2998
        }
    }

    /// <summary>What a card or a command line says of this wing. Null when the words state no height, and for bytes that are no wing: the geometry check names their fault.</summary>
    public static string? Line(string? words, byte[] source)
    {
        if (WingHeightRequest.In(words) is not { } asked) return null;
        if (asked.Problem is not null) return asked.Reading;
        if (FoilSource.Parse(source).Definition is not { Kind: "foil" }) return null;
        try { return Of(asked, source).Words; }
        catch (ContractError error) when (error.Code == WingHeightRequest.RefusalCode) { return $"Your heights cannot stand on this wing. {error.Reason}"; } // COPY-2999
    }
}
