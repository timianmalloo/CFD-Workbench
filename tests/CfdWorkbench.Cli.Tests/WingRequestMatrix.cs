using System.Text.Json;
using CfdWorkbench.Cli;
using CfdWorkbench.Core;
using CfdWorkbench.Core.WingDesign;

/// <summary>
/// Every item of a wing request, given in words, as a flag, and as both in conflict, with and without the ellipse. Each request is then saved
/// and opened again as a brief and as a strategy, and gets a shape as later words. What is compared is the built wings and their receipts.
/// </summary>
internal static class WingRequestMatrix
{
    private const string Rider = "90 kg rider, 10 to 18 kn";

    /// <param name="Words">What the person writes.</param>
    /// <param name="Flag">A flag that says something else; null for an item without one.</param>
    /// <param name="Holds">Whether a built wing holds the words; null for an item that is no size.</param>
    internal sealed record Item(string Name, string Words, string[]? Flag, Func<Wing, bool>? Holds = null);

    internal sealed record Wing(string Title, string Blake3, WingEstimates Size, TipCornerState? Corners, WingArch Arch, int Outline)
    {
        public double Span => Size.OverallSpanMeters * 1000;
        public double Area => Size.AreaSquareMeters * 1e4;
        public double Root => Size.RootChordMeters * 1000;
        public double Tip => Size.TipChordBeforeRoundingMeters * 1000;
        public double Share => 100 * Tip / Root;
    }

    private sealed record Receipt(string Words, bool Used, string? Source, string Message);
    private sealed record Made(string Brief, Wing[] Wings, Receipt[] Receipts);

    internal static readonly Item[] Items =
    [
        new("span-under", "span under 860 mm", ["--max-span-m", "0.80"], w => w.Span < 860),
        new("span-at-most", "span at most 860 mm", ["--max-span-m", "0.80"], w => w.Span <= 860.0001),
        new("span-at-least", "span at least 950 mm", ["--max-span-m", "0.84"], w => w.Span >= 950),
        new("span-range", "span 820 to 860 mm", ["--max-span-m", "0.78"], w => w.Span is >= 820 and <= 860.0001),
        new("area-about", "area 850 cm2", ["--area-cm2", "780"], w => Math.Abs(w.Area / 850 - 1) <= 0.05),
        new("area-under", "area under 820 cm2", ["--area-cm2", "920"], w => w.Area < 820),
        new("area-at-least", "area at least 930 cm2", ["--area-cm2", "780"], w => w.Area >= 930),
        new("area-range", "area 760 to 820 cm2", ["--area-cm2", "920"], w => w.Area is >= 760 and <= 820),
        new("tip-share", "tip chord 25 % of root", ["--taper", "0.35"], w => Math.Abs(w.Share / 25 - 1) <= 0.05),
        new("tip-share-under", "tip chord under 22 % of root", ["--taper", "0.35"], w => w.Share < 22),
        new("tip-share-at-least", "tip chord at least 42 % of root", ["--taper", "0.35"], w => w.Share >= 42),
        new("tip-share-range", "tip chord 20 to 25 % of root", ["--taper", "0.35"], w => w.Share is >= 20 and <= 25),
        new("tip-chord-at-least", "tip chord at least 60 mm", ["--taper", "0.35"], w => w.Tip >= 60),
        new("root-chord", "root chord 125 mm", null, w => Math.Abs(w.Root / 125 - 1) <= 0.05),
        new("root-chord-at-most", "root chord at most 115 mm", null, w => w.Root <= 115),
        new("root-chord-at-least", "root chord at least 145 mm", null, w => w.Root >= 145),
        new("aspect-at-least", "aspect ratio at least 9.5", ["--max-span-m", "0.80"], w => w.Size.AspectRatio >= 9.5),
        new("aspect-range", "aspect ratio 7.5 to 8", ["--max-span-m", "0.80"], w => w.Size.AspectRatio is >= 7.5 and <= 8),
        new("rounded-tips", "rounded tips", null, w => w.Corners is { LeadingRadiusMeters: > 0, TrailingRadiusMeters: > 0 }),
        new("corner-radii", "rounded tips with a leading corner radius of 2 mm and a trailing corner radius of 2 mm", null, w => w.Corners is { LeadingRadiusMeters: >= 0.00199, TrailingRadiusMeters: >= 0.00199 }),
        new("depth", "depth 0.55 m", ["--depth-m", "0.4"]),
        new("water-kind", "fresh water", ["--water", "salt"]),
        new("water-temperature", "water at 22 C", ["--water-temp", "12"]),
    ];

    /// <summary>Runs the matrix and returns the faults, each with its cell. <paramref name="cells"/> counts what was compared.</summary>
    internal static async Task<(List<string> Faults, int Cells)> RunAsync(string root)
    {
        var faults = new List<string>();
        int cells = 0;
        // Every cell has a folder of its own, so the cells run beside each other.
        await Parallel.ForEachAsync(Items.SelectMany(item => new[] { (item, false), (item, true) }), new ParallelOptions { MaxDegreeOfParallelism = Math.Clamp(Environment.ProcessorCount, 2, 6) }, async (one, _) =>
            {
                var (item, ellipse) = one;
                string dir = Directory.CreateDirectory(Path.Combine(root, $"{item.Name}-{ellipse}")).FullName;
                string shape = ellipse ? ", an ellipse" : "";
                string said = $"{Rider}, {item.Words}{shape}", without = Rider + shape;
                var flagged = item.Flag is null ? null : await Strategy(dir, [.. item.Flag, "--prompt", without]);
                foreach (var (way, words, flags) in new (string, string, string[])[] { ("words", said, []), ("flag", without, item.Flag ?? []), ("conflict", said, item.Flag ?? []) })
                {
                    if (way != "words" && item.Flag is null) continue;
                    string cell = $"{item.Name}/{(ellipse ? "ellipse" : "recipe")}/{way}";
                    string brief = Path.Combine(dir, "brief.json"), strategy = Path.Combine(dir, "strategy.json");
                    File.Delete(strategy);
                    void Check(string what, bool ok, string found) { lock (faults) { cells++; if (!ok) faults.Add($"{cell}: {what}: {found}"); } }
                    try
                    {
                        string[] typed = ["--discipline", "surf", .. flags, "--prompt", words];
                        await Json("brief", [.. typed, "--out", brief]);
                        var direct = await Strategy(dir, [.. flags, "--prompt", words], strategy);
                        var saved = await Strategy(dir, ["--brief", brief]);
                        Check("the saved brief gives the same wings", Same(direct.Wings, saved.Wings), Names(saved));
                        Check("the saved brief gives the same receipts", direct.Receipts.SequenceEqual(saved.Receipts), Text(saved));

                        if (way == "flag") continue;
                        string again = Path.Combine(dir, "again.json");
                        var later = await Strategy(dir, ["--brief", brief, "--prompt", "gull wing"], again);
                        var whole = await Strategy(dir, [.. flags, "--prompt", words + ", gull wing"]);
                        Check("a shape as later words keeps the request", Same(whole.Wings, later.Wings), $"{Names(later)} for {Names(whole)}");
                        string second = Path.Combine(dir, "second.json");
                        using (var held = JsonDocument.Parse(await File.ReadAllTextAsync(again))) await File.WriteAllTextAsync(second, held.RootElement.GetProperty("brief").GetRawText());
                        var twice = await Strategy(dir, ["--brief", second]);
                        Check("the later words are saved too", Same(later.Wings, twice.Wings) && later.Wings.Length > 0, Names(twice));

                        if (way == "conflict")
                        {
                            Check("the flag wins over the words", Same(flagged!.Wings, direct.Wings), Names(direct));
                            foreach (var made in new[] { direct, saved, later, twice })
                                Check("the words are named as overridden", made.Receipts.Any(r => !r.Used && r.Source == item.Flag![0] && r.Message.Contains($"your {item.Flag[0]} counts", StringComparison.Ordinal)), Text(made));
                        }
                        if (way == "words" && item.Holds is { } holds)
                            foreach (var made in new[] { direct, saved, later, twice }) Honest(Check, item, holds, made);
                        if (way == "words" && flagged is not null && item.Holds is { } differs)
                            Check("the words change the wing", !Same(flagged.Wings, direct.Wings), Names(direct));
                    }
                    catch (InvalidOperationException error) { Check("it runs", false, error.Message); }
                }
            });
        faults.Sort(StringComparer.Ordinal);
        return (faults, cells);
    }

    /// <summary>A receipt says "used" only for what a wing holds, and it names each wing that does not hold it.</summary>
    private static void Honest(Action<string, bool, string> check, Item item, Func<Wing, bool> holds, Made made)
    {
        string first = string.Join(' ', item.Words.Split(' ').Take(2));
        var own = made.Receipts.Where(r => r.Words.Contains(first, StringComparison.Ordinal) || item.Words.Contains(r.Words, StringComparison.Ordinal)).ToArray();
        check("there is a receipt", own.Length > 0, Text(made));
        foreach (var receipt in own)
        {
            check("used only when a wing holds it", receipt.Used == made.Wings.Any(holds), receipt.ToString());
            foreach (var wing in made.Wings) check("a wing that misses it is named", receipt.Message.Contains(wing.Title, StringComparison.Ordinal) == !holds(wing), $"{wing.Title} {receipt.Message}");
        }
    }

    private static bool Same(Wing[] a, Wing[] b) => a.Select(w => w.Blake3).SequenceEqual(b.Select(w => w.Blake3));
    private static string Names(Made made) => string.Join("; ", made.Wings.Select(w => FormattableString.Invariant($"{w.Title} span {w.Span:0.0} area {w.Area:0.0} root {w.Root:0.0} tip {w.Tip:0.0}")));
    private static string Text(Made made) => string.Join(" | ", made.Receipts.Select(r => $"{r.Words}: {r.Message}"));

    private static async Task<Made> Strategy(string dir, string[] args, string? output = null)
    {
        string[] own = args.Contains("--brief") ? args : ["--discipline", "surf", .. args];
        using var doc = JsonDocument.Parse(await Json("strategize", [.. own, "--candidates", "2", .. output is null ? Array.Empty<string>() : ["--out", output]]));
        return new(doc.RootElement.GetProperty("brief").GetRawText(), [.. doc.RootElement.GetProperty("candidates").EnumerateArray().Select(WingOf)], ReceiptsOf(doc.RootElement));
    }

    internal static Wing WingOf(JsonElement candidate)
    {
        byte[] source = Convert.FromBase64String(string.Concat(candidate.GetProperty("foilDslBase64Chunks").EnumerateArray().Select(c => c.GetString())));
        return new(candidate.GetProperty("archetypeTitle").GetString()!, candidate.GetProperty("sourceBlake3").GetString()!, WingEstimates.From(source, "check", 0), TipCornerState.Of(source), WingArch.Of(source), candidate.GetProperty("planformOutline").GetInt32());
    }

    private static Receipt[] ReceiptsOf(JsonElement root) => !root.TryGetProperty("promptNumbers", out var all) ? [] :
        [.. all.EnumerateArray().Select(n => new Receipt(n.GetProperty("words").GetString()!, n.GetProperty("used").GetBoolean(), n.GetProperty("source").GetString(), n.GetProperty("message").GetString()!))];

    internal static async Task<string> Json(string verb, string[] args)
    {
        var output = new StringWriter();
        int exit = await Cli.RunAsync(["wing", verb, .. args, "--json"], output);
        return exit == 0 ? output.ToString() : throw new InvalidOperationException($"wing {verb} ended with {exit}: {output}");
    }
}
