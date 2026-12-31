using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using static CfdWorkbench.Analysis.Tests.AnalysisChecks;

namespace CfdWorkbench.Analysis.Tests;

internal sealed record BriefDoubt(string Reason, string Choice);
internal sealed record BriefReading(string Quantity, string Role, string Words, string Unit, double? Min, double? Max,
    bool MinStrict = false, bool MaxStrict = false, bool Approx = false, string? Form = null, BriefDoubt? Doubt = null);
internal sealed record BriefLabel(string Id, string Value, string Words);
internal sealed record BriefWish(string Id, string Words, BriefDoubt? Doubt = null);
internal sealed record BriefContext(string Kind, string Words, string Why);
internal sealed record BriefNever(string Quantity, double Value, string Why);
internal sealed record BriefConflict(string Kind, string[] Quantities, string ByHand, string Answer);
internal sealed record StyledBrief(string Name, string Family, string Style, string? FactSet, string[][] Messages, BriefReading[] Readings,
    BriefLabel[] Labels, BriefWish[] Wishes, BriefContext[] Context, BriefNever[] Never, string[] LeftOut, string[] Missing,
    BriefConflict[] Conflicts, string[] NeverGoals, string? Note = null)
{
    public string Text => string.Join("\n\n", Messages.Select(lines => string.Join('\n', lines)));
}
internal sealed record BriefFact(string Quantity, double? Min, double? Max);
internal sealed record BriefFactSet(string Name, double ToleranceRelative, BriefFact[] Quantities, string[] Wishes, Dictionary<string, string> Labels);
internal sealed record BriefStyleCorpus(string Format, int Version, BriefFactSet[] FactSets, StyledBrief[] Briefs)
{
    public static BriefStyleCorpus Load() => JsonSerializer.Deserialize<BriefStyleCorpus>(
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "fixtures", "wing-brief", "brief-styles.json")), JsonSerializerOptions.Web)!;
}

/// <summary>
/// The form of the brief-style corpus (docs/design/brief-style-corpus.md): the file agrees with itself. Each number of a text stands
/// in exactly one reading or context entry, and each expected value is calculated again from the words that carry it. Nothing here
/// calls the product's reader; that check is wired by whoever scores the reader.
/// </summary>
internal static partial class BriefStyleCorpusTests
{
    private const double SeaDensity = 1025, FreshDensity = 1000, Gravity = 9.81, KnotMs = 1852.0 / 3600;
    // assume: no front wing without flaps carries a steady lift coefficient of 2; wrong only if a brief sits between 1.3 and 2, and none does.
    private const double ImpossibleLift = 2.0, PlausibleLift = 1.3;

    private static readonly string[] Roles = ["input", "goal", "limit", "start", "named-not-used"];
    private static readonly Dictionary<string, double> Factor = new(StringComparer.Ordinal)
    {
        ["kg"] = 1, ["lb"] = 0.45359237, ["kn"] = 1, ["km/h"] = 1 / 1.852, ["mm"] = 1, ["cm"] = 10, ["m"] = 1000, ["in"] = 25.4,
        ["cm2"] = 1, ["dm2"] = 100, ["m2"] = 10000, ["in2"] = 6.4516, ["%"] = 1, ["fraction"] = 100, ["-"] = 1, ["degC"] = 1
    };
    private static readonly Dictionary<string, int> NumberWords = new(StringComparer.Ordinal)
    {
        ["one"] = 1, ["two"] = 2, ["three"] = 3, ["four"] = 4, ["five"] = 5, ["six"] = 6, ["seven"] = 7, ["eight"] = 8, ["nine"] = 9, ["ten"] = 10,
        ["eleven"] = 11, ["twelve"] = 12, ["thirteen"] = 13, ["fourteen"] = 14, ["fifteen"] = 15, ["sixteen"] = 16, ["seventeen"] = 17,
        ["eighteen"] = 18, ["nineteen"] = 19, ["twenty"] = 20, ["thirty"] = 30, ["forty"] = 40, ["fifty"] = 50, ["sixty"] = 60, ["seventy"] = 70,
        ["eighty"] = 80, ["ninety"] = 90, ["hundred"] = 100
    };

    // A digit after a letter belongs to a unit or a name (cm2). "one" alone is a pronoun in these texts, so it is not counted.
    [GeneratedRegex(@"(?<![\p{L}\d])(?<!\d[.,])\d+(?:[.,]\d+)?")] private static partial Regex Digits();
    [GeneratedRegex(@"\b(?:(?:one|two|three|four|five|six|seven|eight|nine|ten|eleven|twelve|thirteen|fourteen|fifteen|sixteen|seventeen|eighteen|nineteen|twenty|thirty|forty|fifty|sixty|seventy|eighty|ninety|hundred)(?:[- ](?:and )?(?=(?:one|two|three|four|five|six|seven|eight|nine|ten|eleven|twelve|thirteen|fourteen|fifteen|sixteen|seventeen|eighteen|nineteen|twenty|thirty|forty|fifty|sixty|seventy|eighty|ninety|hundred)\b))?)+\b", RegexOptions.IgnoreCase)]
    private static partial Regex Words();

    internal static void Run()
    {
        Check("BriefStyleCorpus_EachNumberIsReadOrContext_EachValueFollowsFromItsWords", () =>
        {
            var corpus = BriefStyleCorpus.Load();
            Equal("", string.Join("; ", Problems(corpus)), "problems");
            Equal(true, corpus.Briefs.Count(b => b.Family == "same-facts") >= 15 && corpus.Briefs.Count(b => b.Family == "other-facts") >= 10, "both families");
        });
        Check("BriefStyleCorpus_PlantedFaultsAreFound", () =>
        {
            var good = BriefStyleCorpus.Load();
            void Planted(string expected, string name, Func<StyledBrief, StyledBrief> change)
            {
                var bad = good with { Briefs = [.. good.Briefs.Select(b => b.Name == name ? change(b) : b)] };
                Equal(true, !ReferenceEquals(bad.Briefs, good.Briefs) && Problems(bad).Any(p => p.Contains(expected, StringComparison.Ordinal)), $"'{expected}' found in {name}");
            }
            Planted("number 71 ", "a10-beach-story", b => b with { Context = [.. b.Context.Where(c => c.Kind != "other-person")] });
            Planted("riderKg does not follow", "a11-imperial-and-kmh", b => b with { Readings = [.. b.Readings.Select(r => r.Quantity == "riderKg" ? r with { Min = 84, Max = 84 } : r)] });
            Planted("spanMm is neither", "a05-table", b => b with { Readings = [.. b.Readings.Where(r => r.Quantity != "spanMm")] });
            Planted("name twice", "a02-flowing-paragraph", b => b with { Name = "a03-telegram-with-typos" });
            Planted("geometry conflict", "b03-span-area-aspect-contradict", b => b with { Conflicts = [] });
            StyledBrief Marked(StyledBrief b, string quantity, string? form) => b with { Readings = [.. b.Readings.Select(r => r.Quantity == quantity ? r with { Form = form } : r)] };
            Planted("spanMm does not follow", "p03-two-bounds-phone-message", b => Marked(b, "spanMm", null));
            Planted("areaCm2 does not follow", "p03-two-bounds-phone-message", b => Marked(b, "areaCm2", "upper-first"));
            Planted("rootChordMm does not follow", "p03-two-bounds-phone-message", b => Marked(b, "rootChordMm", "upper-first"));
            Planted("spanMm does not follow", "p03-two-bounds-phone-message", b => Marked(b, "spanMm", "a mark that nobody defined"));
            Planted("load conflict", "b02-load-that-cannot-be-carried", b => b with { Conflicts = [] });
        });
    }

    internal static List<string> Problems(BriefStyleCorpus corpus)
    {
        var found = new List<string>();
        foreach (var twice in corpus.Briefs.GroupBy(b => b.Name).Where(g => g.Count() > 1)) found.Add($"{twice.Key}: name twice");
        foreach (var brief in corpus.Briefs)
        {
            void Bad(string what) => found.Add($"{brief.Name}: {what}");
            string text = brief.Text;
            foreach (string words in brief.Labels.Select(l => l.Words).Concat(brief.Wishes.Select(w => w.Words)))
                if (!text.Contains(words, StringComparison.Ordinal)) Bad($"'{words}' is not in the text");
            var spans = new List<(int Start, int End)>();
            foreach (string words in brief.Readings.Select(r => r.Words).Concat(brief.Context.Select(c => c.Words)))
            {
                int at = text.IndexOf(words, StringComparison.Ordinal);
                if (at < 0 || text.IndexOf(words, at + 1, StringComparison.Ordinal) >= 0) Bad($"'{words}' does not stand exactly once in the text");
                else spans.Add((at, at + words.Length));
            }
            foreach (var number in Numbers(text))
                if (spans.Count(s => s.Start <= number.At && number.At < s.End) != 1) Bad($"number {number.Written} at {number.At} is not in exactly one entry");
            foreach (var twice in brief.Readings.GroupBy(r => r.Quantity).Where(g => g.Count() > 1)) Bad($"{twice.Key} is read twice");
            foreach (var reading in brief.Readings)
            {
                if (!Roles.Contains(reading.Role)) Bad($"unknown role {reading.Role}");
                if ((reading.Quantity == "windKn") != (reading.Role == "named-not-used")) Bad($"{reading.Quantity} has the role {reading.Role}");
                if (reading.MinStrict && reading.Min is null || reading.MaxStrict && reading.Max is null) Bad($"{reading.Quantity} is strict at an open end");
                if (!Follows(reading)) Bad($"{reading.Quantity} does not follow from '{reading.Words}'");
            }
            foreach (var never in brief.Never)
                if (brief.Readings.Any(r => r.Quantity == never.Quantity && (r.Min == never.Value || r.Max == never.Value))) Bad($"{never.Quantity} {never.Value} is both read and forbidden");
            foreach (string goal in brief.NeverGoals.Intersect(brief.Wishes.Select(w => w.Id))) Bad($"{goal} is both wished and forbidden");
            foreach (string quantity in brief.Missing.Intersect(brief.Readings.Select(r => r.Quantity))) Bad($"{quantity} is both read and missing");
            CheckFacts(corpus, brief, Bad);
            CheckConflicts(brief, Bad);
        }
        return found;
    }

    private static void CheckFacts(BriefStyleCorpus corpus, StyledBrief brief, Action<string> bad)
    {
        if (brief.FactSet is null) return;
        var facts = corpus.FactSets.Single(f => f.Name == brief.FactSet);
        bool Near(double? a, double? b) => a is null ? b is null : b is not null && Math.Abs(a.Value - b.Value) <= facts.ToleranceRelative * Math.Abs(b.Value);
        void Stated(string id, bool here)
        {
            if (here == brief.LeftOut.Contains(id)) bad($"{id} is neither stated nor left out, or both");
        }
        foreach (var fact in facts.Quantities)
        {
            var reading = brief.Readings.SingleOrDefault(r => r.Quantity == fact.Quantity);
            Stated(fact.Quantity, reading is not null);
            if (reading is not null && !(Near(reading.Min, fact.Min) && Near(reading.Max, fact.Max))) bad($"{fact.Quantity} differs from the facts");
        }
        foreach (string wish in facts.Wishes) Stated(wish, brief.Wishes.Any(w => w.Id == wish));
        foreach (var (id, value) in facts.Labels)
        {
            Stated(id, brief.Labels.Any(l => l.Id == id));
            if (brief.Labels.Any(l => l.Id == id && l.Value != value)) bad($"{id} differs from the facts");
        }
    }

    /// <summary>The conflicts are calculated from the readings alone: an unmarked impossible brief, or a marked possible one, is a fault.</summary>
    private static void CheckConflicts(StyledBrief brief, Action<string> bad)
    {
        BriefReading? Of(string quantity) => brief.Readings.SingleOrDefault(r => r.Quantity == quantity);
        void Agree(string kind, bool impossible)
        {
            if (impossible != brief.Conflicts.Any(c => c.Kind == kind)) bad($"{kind} conflict is {(impossible ? "not marked" : "marked and not there")}");
        }
        BriefReading? span = Of("spanMm"), area = Of("areaCm2"), ratio = Of("aspectRatio");
        double low = Math.Pow((span?.Min ?? 0) / 10, 2) / (area?.Max ?? double.PositiveInfinity);
        double high = Math.Pow((span?.Max ?? double.PositiveInfinity) / 10, 2) / (area?.Min ?? 1e-9);
        Agree("geometry", ratio is not null && (low > (ratio.Max ?? double.PositiveInfinity) || high < (ratio.Min ?? 0)));

        double? slowest = Of("speedKn")?.Min ?? Of("takeoffSpeedKn")?.Max;
        if (slowest is null || area?.Max is null) { Agree("load", false); return; }
        double density = brief.Labels.Any(l => l is { Id: "water", Value: "fresh" }) ? FreshDensity : SeaDensity;
        double load = ((Of("riderKg")?.Max ?? 0) + (Of("gearKg")?.Max ?? 0)) * Gravity;
        double lift = load / (0.5 * density * Math.Pow(slowest.Value * KnotMs, 2) * area.Max.Value * 1e-4);
        if (lift is > PlausibleLift and < ImpossibleLift) bad($"the lift coefficient {lift:F2} at the lowest speed is neither plain nor impossible");
        Agree("load", lift >= ImpossibleLift);
    }

    private static bool Follows(BriefReading reading)
    {
        double[] written = [.. Numbers(reading.Words).Select(n => Convert(n.Value, reading.Unit))];
        bool Is(double? value, double expected) => value is { } v && Math.Abs(v - expected) <= 1e-4;
        return written switch
        {
            [var centre, var tolerance] when reading.Form == "centre-tolerance" => Is(reading.Min, centre - tolerance) && Is(reading.Max, centre + tolerance),
            [var high, var low] when reading.Form == "upper-first" => Is(reading.Min, low) && Is(reading.Max, high) && low < high,
            [var low, var high] when reading.Form is null => Is(reading.Min, low) && Is(reading.Max, high) && low < high,
            [var only] when reading.Form is null => (reading.Min is null || Is(reading.Min, only)) && (reading.Max is null || Is(reading.Max, only)) && (reading.Min ?? reading.Max) is not null,
            _ => false
        };
    }

    private static double Convert(double value, string unit) => unit == "degF" ? (value - 32) / 1.8 : value * Factor[unit];

    private static IEnumerable<(int At, string Written, double Value)> Numbers(string text) =>
        Digits().Matches(text).Select(m => (m.Index, m.Value, double.Parse(m.Value.Replace(',', '.'), CultureInfo.InvariantCulture)))
            .Concat(Words().Matches(text).Where(m => !m.Value.Trim().Equals("one", StringComparison.OrdinalIgnoreCase)).Select(m => (m.Index, m.Value, FromWords(m.Value))))
            .OrderBy(n => n.Item1);

    private static double FromWords(string words)
    {
        int sum = 0;
        foreach (string word in words.ToLowerInvariant().Split([' ', '-'], StringSplitOptions.RemoveEmptyEntries).Where(w => w != "and"))
            sum = word == "hundred" ? Math.Max(sum, 1) * 100 : sum + NumberWords[word];
        return sum;
    }
}
