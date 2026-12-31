using System.Globalization;
using System.Text;
using CfdWorkbench.Core;
using CfdWorkbench.Core.Studio;
using CfdWorkbench.Core.WingDesign;
using static CfdWorkbench.Analysis.Tests.AnalysisChecks;

namespace CfdWorkbench.Analysis.Tests;

/// <summary>One rule that fails safe (CN r4, step 0, read of 2409fba4): each number of a text is used as typed, or it is named.</summary>
internal static class WingRequestRuleTests
{
    internal static void Run()
    {
        Check("CouncilRequest_TwentyFiveBriefs", TwentyFive);
        Check("CouncilRequest_LaterWordsReplaceTheSameQuantity", LaterWords);
        Check("CouncilRequest_EveryNumberIsUsedAsTypedOrNamed", MadeSentences);
        Check("CouncilRequest_DocumentHoldsOnlyWhatWasTyped", DocumentHoldsTyped);
        Check("CouncilRequest_ATurnedValueStaysOut", TurnedValues);
        Check("CouncilRequest_AMissingUnitIsFilledOnlyWhenOneFits", () =>
        {
            foreach (var (text, expected) in new[]
            {
                ("span of ~950", "Span950"), ("span under 95", "Span<950"), ("span 1.05", "Span1050"), ("area 800", "Area800"), ("root chord 115", "RootChord115"), ("span 900 to 950", "Span>=900 Span<=950"),
                // Two units fit, or none, or the quantity has no range that settles it.
                ("tip chord 10", "10:NoUnit"), ("span 20", "20:NoUnit"), ("speeds 10, 14 and 18", "10:NoUnit 14:NoUnit 18:NoUnit"), ("rider 90", "90:NoUnit")
            })
                Equal(expected, Of(text), text);
            Equal(true, WingRequestReader.Read("span of ~950").Readings.Single().UnitFilled);
            Equal(false, WingRequestReader.Read("span 900 to 950 mm").Readings.Single().UnitFilled);
        });
        Check("CouncilRequest_SurroundingsChangeNoMassOrSize", () =>
        {
            Equal("RiderMass90", Of("a 90 kg rider in the bay"));
            Equal("Span<950", Of("span under 950 mm in total on flat days"));
            Equal("17kn", Of("cruise at 17 kn in Maui"));
            // The word that was not understood is named, so that one change is enough.
            Equal("flurn", WingRequestReader.Read("17 kn in a flurn").Numbers.Single().Unused!.Word);
            Equal("Avoid", WingRequestReader.Read("Avoid 17 kn").Numbers.Single().Unused!.Word);
        });
    }

    /// <summary>One line for a reading: what is used with its relation, then what is not with its cause.</summary>
    private static string Of(string text)
    {
        var read = WingRequestReader.Read(text);
        static string R(WingLimitRelation r) => r switch { WingLimitRelation.Below => "<", WingLimitRelation.AtMost => "<=", WingLimitRelation.Above => ">", WingLimitRelation.AtLeast => ">=", _ => "" };
        static string N(double v) => v.ToString("0.####", CultureInfo.InvariantCulture);
        return string.Join(" ", read.Speeds.Where(s => s.Stated).Select(s => R(s.Relation) + N(s.SpeedKn) + "kn")
            .Concat(read.Limits.Select(l => $"{l.Kind}{R(l.Relation)}{N(l.Value)}"))
            .Concat(read.Brief.Where(b => b.Field is WingBriefField.RiderMass or WingBriefField.KitMass).Select(b => $"{b.Field}{R(b.Relation)}{N(b.Value)}"))
            .Concat(read.Numbers.Where(n => n.Unused is not null).Select(n => $"{n.Text}:{n.Unused!.Cause}")));
    }

    private static void TwentyFive()
    {
        var wrong = new List<string>();
        foreach (var (text, expected) in new[]
        {
            ("Foil 11kt", "11kn"), ("Glide 14knots", "14kn"), ("Cruise 9,7kn", "9.7kn"), ("Foil 9,25kn", "9.25kn"), ("Foil 6m/s", "6:OtherThing"),
            ("Ride 11–19kts", "11kn 19kn"), ("Foil 9/14/23kn", "9kn 14kn 23kn"), ("Cruise 12-18kn", "12kn 18kn"), ("Top 23+ kts", ">=23kn"), ("At least 14kn", ">=14kn"),
            ("No more than 16kn", "<=16kn"), ("Avoid 17kn", "17:TurnedAway"), ("Cruise 13kn, not 21kn", "13kn 21:TurnedAway"), ("Wind 16kn, foil 12kn", "12kn 16:Wind"),
            ("Foil 13kn in 21kn winds", "13kn 21:Wind"), ("24kn gusts", "24:Wind"), ("Foil 11kn and 19kn wind", "11kn 19:Wind"), ("Wind speed range 13-27kn", "13:Wind 27:Wind"),
            ("Rider 76,5kg", "RiderMass76.5"), ("Riders 73kg and 86kg", "73:TwoValues 86:TwoValues"), ("Span under 93cm", "Span<930"), ("Span no more than 0,94m", "Span<=940"),
            ("AR 9,4", "AspectRatio9.4"), ("Area 750-850cm²", "Area>=750 Area<=850"), ("Wind speeds 13kts-29kts", "13:Wind 29:Wind")
        })
        {
            string got;
            try { got = Of(text); } catch (ContractError error) { got = error.Reason!; }
            if (got != expected) wrong.Add($"\"{text}\": {got}, expected {expected}");
        }
        Require(wrong.Count == 0, $"{wrong.Count} of 25 briefs are read in another way:\n  " + string.Join("\n  ", wrong));
    }

    private static void TurnedValues()
    {
        var wrong = new List<string>();
        foreach (string text in new[]
        {
            "Avoid: 17 kn", "avoid the following:\n- 17 kn\n- 21 kn", "Not wanted\n- 17 kn", "never, under any circumstances, 17 kn", "instead of 17 kn", "anything but 17 kn", "17 kn is too fast",
            "17 kn, never", "I hate 17 kn", "avoid 17 kn and 21 kn", "not 17 or 21 kn", "avoid 17 kn, 21 kn", "except 17 kn", "17 kn (wind)", "wind (average) 17 kn", "current of 2 kn", "17 kn tidal stream",
            "17 kn breeze", "do not design for a span of 900 mm", "a span of 900 mm is wrong", "no 90 kg rider", "double 17 kn", "half of 17 kn", "17 kn less than now", "17 kn slower", "span 100 mm smaller", "area 300 cm2 up", "additional 12 kn", "3 kn higher", "I would rather not fly 17 kn", "17 kn in a gale", "foil 17 kn in a blow", "17 kn during squalls", "cruise at 17 kn on borrowed kit"
        })
        {
            var read = WingRequestReader.Read(text);
            if (read.Speeds.Any(s => s.Stated) || read.Limits.Count > 0 || read.Brief.Any(b => b.Field != WingBriefField.Wind)) wrong.Add($"\"{text}\": {Of(text)}");
            if (read.Numbers.Any(n => n.Unused is null)) wrong.Add($"\"{text}\": a number is not named");
        }
        Require(wrong.Count == 0, $"{wrong.Count} turned values are used:\n  " + string.Join("\n  ", wrong));
    }

    /// <summary>Nothing in the brief document says "stated" that the person did not type.</summary>
    private static void DocumentHoldsTyped()
    {
        var area = StudioBriefExtractor.ExtractFromPlainText("90 kg rider, area 750-850cm2, cruise 13..17 kn").Document;
        Equal("@inferred", area.FindConstraint("target_area")!.Tag.Kind);
        Equal("@inferred", area.FindObjective("cruise_speed")!.Tag.Kind);
        var span = StudioBriefExtractor.ExtractFromPlainText("span under 93cm").Document.FindConstraint("max_span")!;
        Equal(StudioBriefExtractor.StrictLimit, span.Tag.Rationale);
        Equal(false, StudioBriefExtractor.ExtractFromPlainText("Riders 73kg and 86kg").Document.Rider.Find("mass")!.Tag.Kind == "@stated");
        foreach (string text in new[] { "Wind speed range 13-27kn", "avoid a cruise speed of 17 kn", "90 kg rider, 24kn gusts" })
            Equal(false, StudioBriefExtractor.ExtractFromPlainText(text).Document.Objectives.Any(o => o.Key is "takeoff_speed" or "top_speed" && o.Tag.Kind == "@stated"), text);
    }

    private sealed record Part(int At, double Value, string Kind, WingLimitRelation Relation, bool Turned);

    /// <summary>Words that the person adds later, behind a heading of Workbench, replace the same quantity. Other quantities stand.</summary>
    private static void LaterWords()
    {
        const string head = "\n\nAdditional designer goal/criterion override:\n";
        string Of(string text)
        {
            var r = WingRequestReader.Read(text);
            return string.Join(" ", r.Speeds.Where(s => s.Stated).Select(s => N(s.SpeedKn) + "kn").Concat(r.Limits.Select(l => l.Kind + N(l.Value))).Concat(r.Brief.Where(b => b.Field == WingBriefField.RiderMass).Select(b => N(b.Value) + "kg"))
                .Concat(r.Readings.Where(x => x.Unused is not null).Select(x => N(x.Values[0]) + ":" + x.Unused!.Cause)));
        }
        static string N(double v) => v.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
        foreach (var (text, expected) in new[]
        {
            ("80 kg rider, 12 and 16 kn, area 800 cm2" + head + "10 and 20 kn", "10kn 20kn Area800 80kg 12:Replaced"),
            ("80 kg rider, 12 and 16 kn" + head + "95 kg rider", "12kn 16kn 95kg 80:Replaced"),
            ("span under 950 mm, 12 and 16 kn" + head + "span under 900 mm", "12kn 16kn Span900 950:Replaced"),
            // A lower end beside an upper one adds to it. One that contradicts it replaces it.
            ("span under 950 mm" + head + "span above 800 mm", "Span950 Span800"),
            ("span under 950 mm" + head + "span above 1000 mm", "Span1000 950:Replaced"),
            // Words that add do not replace.
            ("10 and 20 kn" + head + "also 25 kn", "10kn 20kn 25kn"),
            ("10 and 20 kn" + head + "cruise 15 kn", "10kn 15kn 20kn"),
            ("10 and 20 kn, cruise 14 kn" + head + "cruise 15 kn", "10kn 15kn 20kn 14:Replaced"),
            // A later value that is not used replaces nothing.
            ("10 and 20 kn" + head + "avoid 17 kn", "10kn 20kn 17:TurnedAway"),
            ("12 and 16 kn\nClarification (q3_speed_cavitation): 10 and 20 kn", "10kn 20kn 12:Replaced"),
            ("12 and 16 kn" + head + "11 and 17 kn" + head + "10 and 20 kn", "10kn 20kn 12:Replaced 11:Replaced"),
            // A list of speeds behind the name of another value, in one text.
            ("80 kg rider, 12 and 16 kn", "12kn 16kn 80kg"), ("80 kg rider, 12, 14 and 16 kn", "12kn 14kn 16kn 80kg"), ("80 kg rider, AR 9, 10 to 20 kn", "10kn 20kn AspectRatio9 80kg"),
            // In one text the two stand as before.
            ("span 900 mm, span 950 mm", "900:TwoValues 950:TwoValues")
        })
            Equal(expected, Of(text), text);
    }

    /// <summary>
    /// Sentences from parts, with an oracle that knows which value is turned away and what each limit means. A used number must
    /// be what the oracle says, in the document too. A clean clause that stands alone must be used, so refusing all is no way out.
    /// </summary>
    private static void MadeSentences()
    {
        const int Count = 6000;
        var random = new Random(20261230);
        T Pick<T>(params T[] of) => of[random.Next(of.Length)];
        string[] names = ["", "kn", "Span", "Area", "AspectRatio", "RootChord", "TipChord", "RiderMass"];
        var wrong = new List<string>();
        int used = 0, all = 0, alone = 0, refused = 0;
        for (int k = 0; k < Count && wrong.Count < 12; k++)
        {
            var text = new StringBuilder();
            var parts = new List<Part>();
            int clauses = random.Next(1, 4);
            for (int c = 0; c < clauses; c++)
            {
                if (c > 0) text.Append(Pick(", ", " and ", ". ", "; ", " but ", " in ", " with ", " or ", "\n", " "));
                string kind = names[random.Next(1, names.Length)];
                var (name, value, unit) = kind switch
                {
                    "kn" => (Pick("", "foil ", "cruise at ", "foiling speed ", "top speed "), Math.Round(random.Next(80, 300) / 10.0, random.Next(2)), Pick("kn", " kn", " knots", "kts")),
                    "Span" => (Pick("span ", "wingspan of ", "total span "), Pick<double>(random.Next(700, 1300)), Pick("mm", " mm")),
                    "Area" => (Pick("area ", "surface area of "), Pick<double>(random.Next(500, 1800)), Pick("cm2", " cm²")),
                    "AspectRatio" => (Pick("AR ", "aspect ratio of "), Math.Round(random.Next(50, 140) / 10.0, 1), ""),
                    "RootChord" => (Pick("root chord ", "root chord of "), Pick<double>(random.Next(90, 240)), Pick("mm", " mm")),
                    "TipChord" => (Pick("tip chord ", "tip chord of "), Pick<double>(random.Next(15, 80)), " mm"),
                    _ => (Pick("", "rider "), Pick<double>(random.Next(45, 120)), Pick("kg", " kg"))
                };
                // Words that turn the value, words that nobody knows, and a wind on either side.
                int turn = random.Next(6);
                bool wind = turn == 0 && kind == "kn", turned = wind || turn == 1;
                string before = wind ? Pick("wind ", "gusts of ", "", "") : turn == 1 ? Pick("avoid ", "not ", "never ", "instead of ", "except ", "forget ", "flummox ", "without ", "I dread ") : "";
                string behind = wind && before.Length == 0 ? Pick(" wind", " winds", " of wind", " gusts") : "";
                var (limit, relation) = turned ? ("", WingLimitRelation.About) : random.Next(3) == 0
                    ? Pick(("under ", WingLimitRelation.Below), ("no more than ", WingLimitRelation.AtMost), ("at least ", WingLimitRelation.AtLeast), ("not over ", WingLimitRelation.AtMost),
                        ("above ", WingLimitRelation.Above), ("max ", WingLimitRelation.AtMost), ("not less than ", WingLimitRelation.AtLeast)) : ("", WingLimitRelation.About);
                if (limit.Length > 0) name = name.Replace(" of ", " ").Replace(" at ", " ");
                else if (!turned && random.Next(6) == 0) (behind, relation) = Pick((" max", WingLimitRelation.AtMost), (" or more", WingLimitRelation.AtLeast), (" or less", WingLimitRelation.AtMost), (" minimum", WingLimitRelation.AtLeast));
                // Words behind the value that say where or when. Unknown ones turn a speed, and never a mass or a size.
                string place = "";
                if (!turned && behind.Length == 0 && random.Next(4) == 0)
                {
                    bool known = random.Next(3) == 0;
                    place = Pick(" in ", " at ", " on ", " during ", " into ") + (known ? Pick("Maui", "the Gorge", "Cape Town", "waves") : Pick("a flurn", "zorble", "the blick of it", "plonks", "heavy flurn"));
                    turned = !known && kind == "kn";
                }
                text.Append(before).Append(name).Append(limit);
                parts.Add(new(text.Length, value, kind, relation, turned));
                text.Append(value.ToString("0.##", CultureInfo.InvariantCulture)).Append(unit).Append(behind).Append(place);
            }
            string sentence = text.ToString();
            WingRequest read;
            try { read = WingRequestReader.Read(sentence); } catch (ContractError error)
            {
                // A line that is refused is named. "AR 12 104 kg" looks like 12,104 kg. A clean clause alone is never refused.
                refused++;
                if (parts.Count == 1 || !error.Reason!.Contains('"' + sentence.Split('\n', ';').First(l => error.Reason.Contains(l.Trim(), StringComparison.Ordinal)).Trim(), StringComparison.Ordinal)) wrong.Add($"\"{sentence}\": {error.Reason}");
                continue;
            }
            var stated = Stated(sentence);
            if (read.Numbers.Count != parts.Count) wrong.Add($"\"{sentence}\": {read.Numbers.Count} numbers of {parts.Count}");
            foreach (var part in parts)
            {
                all++;
                var number = read.Numbers.SingleOrDefault(n => n.Index == part.At);
                if (number is null) { wrong.Add($"\"{sentence}\": {part.Value} is gone"); continue; }
                if (number.Unused is not null)
                {
                    if (!part.Turned && parts.Count == 1) wrong.Add($"\"{sentence}\": a clean clause is not used: {Of(sentence)}");
                    continue;
                }
                used++;
                if (parts.Count == 1) alone++;
                bool right = !part.Turned && (part.Kind switch
                {
                    "kn" => read.Speeds.Any(s => s.SpeedKn == part.Value) && read.Readings.Any(r => r.Use == WingNumberUse.Speed && r.Values.Contains(part.Value) && r.Relation == part.Relation),
                    "RiderMass" => read.Brief.Any(b => b.Field == WingBriefField.RiderMass && b.Value == part.Value && b.Relation == part.Relation),
                    _ => read.Limits.Any(l => l.Kind.ToString() == part.Kind && l.Value == part.Value && l.Relation == part.Relation)
                });
                if (!right) wrong.Add($"\"{sentence}\": {part.Value} is used as {Of(sentence)}, typed as {part.Kind} {part.Relation}{(part.Turned ? ", turned away" : "")}");
            }
            // The document of the brief is no second reading: what it calls stated is a number that was used.
            foreach (double value in stated.Where(v => !parts.Any(p => !p.Turned && Math.Abs(p.Value - v) < 1e-9))) wrong.Add($"\"{sentence}\": the document states {value}");
        }
        Require(wrong.Count == 0, "a number is used in another way than it was typed:\n  " + string.Join("\n  ", wrong));
        Require(used > all / 3 && alone > 800, $"Too little is read: {used} of {all}, {alone} alone.");
        Console.WriteLine($"INFO made sentences: {Count}, numbers {all}, used {used}, named {all - used}, sentences refused {refused}");
        Require(refused < Count / 50, $"{refused} of {Count} sentences are refused.");
    }

    private static double[] Stated(string text)
    {
        var doc = StudioBriefExtractor.ExtractFromPlainText(text).Document;
        return [.. doc.Envelope.Where(c => c.Tag.Kind == "@stated" && c.Quantity is not null).Select(c => c.Key == "taper" ? c.Quantity!.Value * 100 : c.Quantity!.Value),
            .. doc.Objectives.Where(o => o.Tag.Kind == "@stated" && o.Quantity is not null).Select(o => o.Quantity!.Value),
            .. doc.Rider.Fields.Where(f => f.Tag.Kind == "@stated").Select(f => f.Quantity.Value)];
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
