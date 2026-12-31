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
        Check("CouncilRequest_TwentyFiveMoreBriefs", TwentyFiveMore);
        Check("CouncilRequest_AThingOwnsItsValues", ThingsOwn);
        Check("CouncilRequest_TheStructuredBrief", Structured);
        Check("CouncilRequest_TheSameFactsInEveryForm", SameFacts);
        Check("CouncilRequest_LaterWordsReplaceTheSameQuantity", LaterWords);
        Check("CouncilRequest_ARangeOfSpeedsIsKept", SpeedRanges);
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

    /// <summary>The reading, and what the document makes of it: temperature, depth and the objectives, stated or derived.</summary>
    private static string Whole(string text)
    {
        var doc = StudioBriefExtractor.ExtractFromPlainText(text).Document;
        static string N(double v) => v.ToString("0.####", CultureInfo.InvariantCulture);
        return Of(text) + (doc.Water.TempTag?.Kind == "@stated" ? $" water{N(doc.Water.Temp.Value)}" : "") + (doc.Water.DepthRefTag?.Kind == "@stated" ? $" depth{N(doc.Water.DepthRef!.Value)}" : "") +
            string.Concat(doc.Objectives.Where(o => o.Tag.Kind != "@defaulted" && o.Quantity is not null).Select(o => $" {o.Key}{o.Comparator}{N(o.Quantity!.Value)}"));
    }

    private static void Table((string Text, string Expected)[] rows)
    {
        var wrong = new List<string>();
        foreach (var (text, expected) in rows)
        {
            string got;
            try { got = Whole(text); } catch (ContractError error) { got = error.Reason!; }
            if (got.Trim() != expected) wrong.Add($"\"{text}\": {got}, expected {expected}");
        }
        Require(wrong.Count == 0, $"{wrong.Count} of {rows.Length} texts are read in another way:\n  " + string.Join("\n  ", wrong));
    }

    /// <summary>The second read of Astra, on 4ca139e3, with the whole result.</summary>
    private static void TwentyFiveMore()
    {
        Table([
            ("Rider90kg", "RiderMass90"), ("Ninety kilograms", "RiderMass90"), ("Crusie 13kn", "13:UnknownWord"), ("Rider 80kg. Rider 85kg", "80:TwoValues 85:TwoValues"), ("Top 18kn. Top 22kn", "18:TwoValues 22:TwoValues"),
            ("My old 900 was too small", "900:UnknownWord"), ("Axis 999", "999:UnknownWord"), ("GONG 1100", "1100:UnknownWord"), ("Budget $950", "950:UnknownWord"), ("By 6/12, 15kn", "15kn 6:NoUnit 12:NoUnit"),
            ("Waves 1.5m", "1.5:OtherThing"), ("85cm mast", "85:OtherThing"), ("Tail 250cm²", "250:OtherThing"), ("Cruise 30km/h", "16.2kn cruise_speed~16.2"), ("Ride 18mph", "15.64kn"),
            ("Water not 18°C", "18:TurnedAway"), ("Water 18°C. Water 21°C", "18:TwoValues 21:TwoValues"), ("Wind speed, 18kn", "18:Wind"), ("Top at most 18kn", "<=18kn top_speed<=18"), ("Depth 50cm", "depth0.5"),
            ("Board area 900cm²", "900:OtherThing"), ("Span 95", "Span950"), ("I’m 82kg", "RiderMass82"), ("Cruise 15kn offshore", "15kn cruise_speed~15"), ("Foil 17kn in Maui", "17kn"),
            // The same causes in other words.
            ("Wind 16kn", "16:Wind"), ("Wind 16kn, foil 12kn", "12kn 16:Wind"), ("ten to twenty knots", "10kn 20kn"), ("twenty-two knots", "22kn"), ("two riders 80 kg", "two:NoUnit 80:UnknownWord"), ("five and a half kg", "five and a half:OtherThing"),
            ("nine hundred fifty mm span", "nine hundred fifty:OtherThing"), ("AR9", "AspectRatio9"), ("span950mm", "Span950"), ("H105, 15 kn", "15kn 105:NoUnit"), ("15 1/2 kn", "15:Conflict 1:Conflict 2:Conflict"),
            ("June 15, 10 to 20 kn", "10kn 20kn 15:UnknownWord"), ("8/16.5/25 kn", "8kn 16.5kn 25kn"), ("20 to 30 km/h", "10.8kn 16.2kn"), ("top 20 mph", "17.38kn top_speed>=17.38"), ("water 18 °C", "water18"), ("air temperature, 30 °C", "30:OtherThing"),
            ("I am 82 kg", "RiderMass82"), ("take-off at least 9 kn", ">=9kn takeoff_speed>=9")
        ]);
        Equal(0.5, WingRequestReader.Read("Depth 50cm").Readings.Single().Values[0], "the depth is shown in metres");
        Equal(12.0, WingRequestReader.Read("rounded tip, radius 1.2 cm").Readings.Single().Values[0], "a radius is shown in millimetres");
    }

    /// <summary>A thing that is not the front wing owns the values that it can have, across a comma, until the front wing is named.</summary>
    private static void ThingsOwn()
    {
        Table([
            ("board, area 900 cm²", "900:OtherThing"), ("small board, area 900 cm²", "900:OtherThing"), ("small board, front wing area 900 cm²", "Area900"), ("small board, span 950 mm", "Span950"), ("900 cm² board", "900:OtherThing"),
            ("tail span 400 mm, area 250 cm²", "400:OtherThing 250:OtherThing"), ("tail area 250 cm², front wing area 900 cm²", "Area900 250:OtherThing"), ("85 cm mast, area 900 cm²", "Area900 85:OtherThing"),
            ("stabiliser, 250 cm², 15 kn", "15kn 250:OtherThing"), ("hand wing, area 5 m²", "5:OtherThing"), ("18 kn, wind", "18:Wind"), ("wind, 18 kn", "18:Wind"), ("light wind, foil speed 18 kn", "18kn"),
            ("wind 12 kn, 18 kn", "12:Wind 18:Wind"), ("for waves, span 950 mm", "Span950"), ("Tail:\n- area 250 cm²", "250:OtherThing"), ("my wife, 60 kg", "60:OtherThing"), ("rear wing area 250 cm²", "250:OtherThing"),
            ("Board area 900cm². Area 800 cm²", "Area800 900:OtherThing")
        ]);
        Equal("board", WingRequestReader.Read("small board, area 900 cm²").Readings.Single().Unused!.Word);
    }

    /// <summary>The second reference brief of the human, with headings and lists. The table is in the design, round r4.</summary>
    private static void Structured()
    {
        string typed = File.ReadAllText(Path.Combine(Path.GetDirectoryName(Self())!, "..", "fixtures", "wing-brief", "human-prompt-2-structured.txt")).ReplaceLineEndings("\n");
        foreach (string text in new[] { typed, typed.Replace('\n', ' ') })
        {
            Equal("8kn 22kn RootChord>=115 RootChord<=130 Area>=650 Area<=800 AspectRatio>=10 AspectRatio<=12 Span<950 KitMass<8 RiderMass90 10:Wind 30:Wind 35:OtherThing 39:OtherThing takeoff_speed<=8 top_speed>=22".Replace("KitMass<8 RiderMass90", "RiderMass90 KitMass<8"),
                Whole(text).Trim(), "the structured brief");
            var read = WingRequestReader.Read(text);
            Equal(new WingSpeedRange(8, 22), read.SpeedRange);
            Equal("11 About", string.Join("|", read.Brief.Where(b => b.Field == WingBriefField.RootThickness).Select(b => FormattableString.Invariant($"{b.Value} {b.Relation}"))), "the thickness is a start, no limit");
            Require(read.Limits.All(l => !l.Wish), "a line under constraints is a limit");
            foreach (string wish in new[] { "tapered surf optimized outline", "pitch stable", "rounded tips", "gull wing (moustache wing) to address ventilation concerns", "rider capabilities: advanced" })
                Require(read.Wishes.Contains(wish), $"no line keeps \"{wish}\": {string.Join(" | ", read.Wishes)}");
            Require(read.Wishes.Any(w => w.StartsWith("smooth riding", StringComparison.Ordinal) && w.Contains("rear loading", StringComparison.Ordinal)), "the loading is kept");
            Require(!read.Wishes.Any(w => w is "goals" or "constraints" or "characteristics"), "a heading is no wish");
            var document = StudioBriefExtractor.ExtractFromPlainText(text).Document;
            Equal("@inferred", document.FindConstraint("target_area")!.Tag.Kind, "725 cm² is planned, not stated");
        }
        Require(WingRequestReader.Read("goals\n- span under 950 mm\nconstraints\n- area 650 to 800 cm2").Limits.Select(l => l.Wish).SequenceEqual([true, false, false]), "a goal is no limit");
        // The speeds under "goals" are measured whole.
        Equal("8 15 22", string.Join(" ", WingRequestReader.Read(typed).Speeds.Select(s => s.SpeedKn)));
        Table([("Foil #3, 15kn", "15kn 3:NoUnit"), ("Cruise 15kn +/- 2kn", "15kn 2:Conflict cruise_speed~15"), ("Wave speed 12kn", "12:Wind"), ("span 900 -> 950 mm", "Span>=900 Span<=950"), ("root chord 115mm→130mm", "RootChord>=115 RootChord<=130")]);
    }

    private static string Self([System.Runtime.CompilerServices.CallerFilePath] string self = "") => self;

    /// <summary>The same facts give the same reading as prose, as a list, under headings, with colons and with arrows.</summary>
    private static void SameFacts()
    {
        var random = new Random(20261231);
        var wrong = new List<string>();
        for (int k = 0; k < 1500 && wrong.Count < 10; k++)
        {
            int Next(int low, int high) => random.Next(low, high);
            int v1 = Next(7, 13), v2 = Next(17, 27), w1 = Next(8, 14), w2 = Next(18, 34), a1 = Next(500, 800), a2 = Next(850, 1500), c1 = Next(90, 120), c2 = Next(125, 180), span = Next(800, 1300), kg = Next(50, 110), kit = Next(4, 12), r1 = Next(5, 9), r2 = Next(10, 14);
            // name, value as a range, its unit, and whether it is a goal
            var facts = new (string Name, string Low, string High, string Unit, bool Goal)[]
            {
                ("wind range", $"{w1}", $"{w2}", "kts", true), ("speed range", $"{v1}", $"{v2}", "kts", true), ("rider weight", $"{kg}", "", "kg", true), ("board and equipment weight", $"under {kit}", "", "kg", true),
                ("root chord", $"{c1}", $"{c2}", "mm", false), ("projected area", $"{a1}", $"{a2}", "cm2", false), ("aspect ratio", $"{r1}", $"{r2}", "", false), ("span", $"under {span}", "", "mm", false)
            }.Where(_ => random.Next(4) > 0).OrderBy(f => !f.Goal).ToArray();
            if (facts.Length == 0) continue;
            string Fact((string Name, string Low, string High, string Unit, bool Goal) f, string form) => f.High.Length == 0 ? $"{f.Name}{(form is "colon" ? ":" : "")} {f.Low}{f.Unit}" : form switch
            {
                "colon" => $"{f.Name}: {f.Low}{f.Unit} to {f.High}{f.Unit}", "arrow" => $"{f.Name} {f.Low}{f.Unit} -> {f.High}{f.Unit}", "in" => $"{f.Name} in the {f.Low}{f.Unit} to {f.High}{f.Unit} range",
                "between" => $"{f.Name} between {f.Low} and {f.High} {f.Unit}", _ => $"{f.Name} {f.Low} to {f.High} {f.Unit}"
            };
            var forms = new Dictionary<string, string>
            {
                ["prose"] = string.Join(". ", facts.Select(f => Fact(f, "prose"))) + ".", ["commas"] = string.Join(", ", facts.Select(f => Fact(f, "prose"))), ["between"] = string.Join("; ", facts.Select(f => Fact(f, "between"))),
                ["list"] = "make a wing\n" + string.Join("\n", facts.Select(f => "- " + Fact(f, "in"))), ["colons"] = string.Join("\n", facts.Select(f => Fact(f, "colon"))), ["arrows"] = string.Join("\n", facts.Select(f => "- " + Fact(f, "arrow"))),
                ["headings"] = "goals\n" + string.Join("\n", facts.Where(f => f.Goal).Select(f => "- " + Fact(f, "in"))) + "\n\nconstraints\n" + string.Join("\n", facts.Where(f => !f.Goal).Select(f => "- " + Fact(f, "in"))),
            };
            forms["one line"] = forms["headings"].Replace('\n', ' ');
            string Key(string text) { try { return string.Join(" ", Whole(text).Split(' ', StringSplitOptions.RemoveEmptyEntries).Order(StringComparer.Ordinal)); } catch (ContractError error) { return error.Reason!; } }
            string first = Key(forms["prose"]);
            // And it is the right one: each fact is in it, and the wind is named.
            int numbers = facts.Sum(f => f.High.Length == 0 ? 1 : 2), used = first.Split(' ').Count(p => !p.Contains(':'));
            int wind = facts.Any(f => f.Name == "wind range") ? 2 : 0;
            if (first.Split(' ').Count(p => p.EndsWith(":Wind", StringComparison.Ordinal)) != wind || first.Split(' ').Count(p => p.Contains(':')) != wind) wrong.Add($"\"{forms["prose"]}\": {first}");
            foreach (var (form, text) in forms) if (Key(text) != first) wrong.Add($"{form} \"{text.Replace("\n", "\\n")}\": {Key(text)}\n      prose: {first}");
        }
        Require(wrong.Count == 0, "the same facts are read in two ways:\n  " + string.Join("\n  ", wrong));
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
            if (read.Speeds.Any(s => s.Stated) || read.Limits.Count > 0 || read.Brief.Count > 0) wrong.Add($"\"{text}\": {Of(text)}");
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

    private sealed record Part(int At, double Value, string Kind, WingLimitRelation Relation, bool Turned, string? Objective = null);

    private static string Words(int n)
    {
        string[] ones = ["", "one", "two", "three", "four", "five", "six", "seven", "eight", "nine", "ten", "eleven", "twelve", "thirteen", "fourteen", "fifteen", "sixteen", "seventeen", "eighteen", "nineteen"];
        string[] tens = ["", "", "twenty", "thirty", "forty", "fifty", "sixty", "seventy", "eighty", "ninety"];
        return n < 20 ? ones[n] : tens[n / 10] + (n % 10 == 0 ? "" : "-" + ones[n % 10]);
    }

    /// <summary>A range of speeds is not two single speeds.</summary>
    private static void SpeedRanges()
    {
        foreach (var (text, low, high) in new[]
        {
            ("10 to 20 kn", 10.0, 20.0), ("between 10 and 20 kn", 10, 20), ("10-20 kn", 10, 20), ("at least 12 kn, at most 18 kn", 12, 18), ("20 to 10 kn", 10, 20),
            ("10 to 20 kn, cruise 14 to 16 kn", 10, 20), ("12 and 16 kn" + "\n\nAdditional designer goal/criterion override:\n" + "10 to 20 kn", 10, 20),
            ("10 and 20 kn", 0, 0), ("10, 15 and 20 kn", 0, 0), ("at least 12 kn", 0, 0), ("wind 12 to 25 kn", 0, 0), ("foil 10 and 20 kn, wind 12 to 25 kn", 0, 0),
            ("10 to 20 kn" + "\n\nAdditional designer goal/criterion override:\n" + "12 and 16 kn", 0, 0)
        })
            Equal(low == 0 ? null : new WingSpeedRange(low, high), WingRequestReader.Read(text).SpeedRange, text);
        foreach (var (text, low, high) in new[]
        {
            ("10 to 20 kn, cruise 14 to 16 kn", 14.0, 16.0), ("10 to 20 kn, cruise 15 kn", 15, 15), ("cruise at 15 kn", 15, 15), ("cruising between 14 and 16 kn", 14, 16),
            ("10 to 20 kn", 0, 0), ("cruise in 15 kn of wind", 0, 0), ("avoid a cruise of 15 kn", 0, 0), ("top speed 25 kn", 0, 0)
        })
            Equal(low == 0 ? null : new WingSpeedRange(low, high), WingRequestReader.Read(text).CruiseRange, text);
    }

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
        string[] names = ["", "kn", "kn", "Span", "Area", "AspectRatio", "RootChord", "TipChord", "RiderMass", "WaterTemperature"];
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
                    "WaterTemperature" => (Pick("water ", "sea water at "), Pick<double>(random.Next(5, 31)), Pick("°C", " °C")),
                    _ => (Pick("", "rider ", "I'm "), Pick<double>(random.Next(45, 120)), Pick("kg", " kg"))
                };
                // A date, a count or a part of a word stands before the clause: seen, and in no list.
                if (random.Next(8) == 0)
                {
                    string lead = Pick("by 6/12, ", "6/12/2027: ", "two boards. ", "H105, ", "for three people; ", "June 15, ");
                    foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(lead, @"\d+|two|three")) parts.Add(new(text.Length + m.Index, 0, "", WingLimitRelation.About, true));
                    text.Append(lead);
                }
                // Another thing owns the value, in the same words, across a comma, or behind one.
                string owner = kind is "Area" or "Span" or "kn" && random.Next(7) == 0 ? kind == "kn" ? Pick("wind speed, ", "wind, ", "gusts, ") : kind == "Area" ? Pick("board, ", "tail ", "stabiliser, ", "sail ", "board ") : Pick("tail, ", "stabiliser ", "kite, ") : "";
                if (owner.Length > 0) { name = kind == "kn" ? "" : name.Replace("wingspan of ", "span "); text.Append(owner); }
                // Numbers that touch letters, numbers as words, and other units of a speed.
                string typed = value.ToString("0.##", CultureInfo.InvariantCulture);
                if (owner.Length == 0 && random.Next(6) == 0)
                {
                    if (kind is "RiderMass" or "kn" && value == Math.Floor(value) && value < 100) typed = Words((int)value);
                    else if (kind == "kn") { unit = Pick("km/h", " km/h", " mph"); value = Math.Round(value * 1.6); typed = value.ToString(CultureInfo.InvariantCulture); value = Math.Round(value * (unit == " mph" ? 1609.344 : 1000) / 1852, 2); }
                    else if (kind is "Span" or "Area" && name is "span " or "area ") name = name.TrimEnd();
                }
                // Words that turn the value, words that nobody knows, and a wind on either side.
                int turn = random.Next(6);
                bool wind = turn == 0 && kind == "kn" && owner.Length == 0, turned = wind || turn == 1 || owner.Length > 0;
                string before = wind ? Pick("wind ", "gusts of ", "", "") : turn == 1 && owner.Length == 0 ? Pick("avoid ", "not ", "never ", "instead of ", "except ", "forget ", "flummox ", "without ", "I dread ") : "";
                string behind = wind && before.Length == 0 ? Pick(" wind", " winds", " of wind", " gusts") : "";
                var (limit, relation) = turned ? ("", WingLimitRelation.About) : random.Next(3) == 0
                    ? Pick(("under ", WingLimitRelation.Below), ("no more than ", WingLimitRelation.AtMost), ("at least ", WingLimitRelation.AtLeast), ("not over ", WingLimitRelation.AtMost),
                        ("above ", WingLimitRelation.Above), ("max ", WingLimitRelation.AtMost), ("not less than ", WingLimitRelation.AtLeast)) : ("", WingLimitRelation.About);
                if (limit.Length > 0 && !name.EndsWith(' ')) name += " ";
                if (kind == "WaterTemperature") (limit, relation) = ("", WingLimitRelation.About);
                if (limit.Length > 0) name = name.Replace(" of ", " ").Replace(" at ", " ");
                else if (!turned && kind != "WaterTemperature" && random.Next(6) == 0) (behind, relation) = Pick((" max", WingLimitRelation.AtMost), (" or more", WingLimitRelation.AtLeast), (" or less", WingLimitRelation.AtMost), (" minimum", WingLimitRelation.AtLeast));
                // Words behind the value that say where or when. Unknown ones turn a speed, and never a mass or a size.
                string place = "";
                if (!turned && kind != "WaterTemperature" && behind.Length == 0 && random.Next(4) == 0)
                {
                    bool known = random.Next(3) == 0;
                    place = Pick(" in ", " at ", " on ", " during ", " into ") + (known ? Pick("Maui", "the Gorge", "Cape Town", "waves") : Pick("a flurn", "zorble", "the blick of it", "plonks", "heavy flurn"));
                    turned = !known && kind == "kn";
                }
                text.Append(before).Append(name).Append(limit);
                parts.Add(new(text.Length, value, kind, relation, turned, kind == "kn" && !turned ? name.StartsWith("top", StringComparison.Ordinal) ? "top_speed" : name.StartsWith("cruise", StringComparison.Ordinal) ? "cruise_speed" : null : null));
                text.Append(typed).Append(unit).Append(behind).Append(place);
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
                    "WaterTemperature" => read.Brief.Any(b => b.Field == WingBriefField.WaterTemperature && b.Value == part.Value),
                    "RiderMass" => read.Brief.Any(b => b.Field == WingBriefField.RiderMass && b.Value == part.Value && b.Relation == part.Relation),
                    _ => read.Limits.Any(l => l.Kind.ToString() == part.Kind && l.Value == part.Value && l.Relation == part.Relation)
                });
                if (!right) wrong.Add($"\"{sentence}\": {part.Value} is used as {Of(sentence)}, typed as {part.Kind} {part.Relation}{(part.Turned ? ", turned away" : "")}");
            }
            // An objective is a speed that the words give this name, with the direction of the words. Nothing else makes one.
            var document = StudioBriefExtractor.ExtractFromPlainText(sentence).Document;
            foreach (var aim in document.Objectives.Where(o => o.Tag.Kind != "@defaulted" && o.Quantity is not null))
                if (!parts.Any(p => p.Objective == aim.Key && Math.Abs(p.Value - aim.Quantity!.Value) < 1e-9 && (aim.Key != "top_speed" || aim.Comparator == (p.Relation is WingLimitRelation.Below or WingLimitRelation.AtMost ? "<=" : ">="))))
                    wrong.Add($"\"{sentence}\": the objective {aim.Key} {aim.Comparator} {aim.Quantity!.Value}");
            // The water of the document is a temperature that was used, and only one.
            if (document.Water.TempTag?.Kind == "@stated" && !(parts.Where(p => p.Kind == "WaterTemperature").ToArray() is [{ Turned: false } only] && only.Value == document.Water.Temp.Value || parts.Count(p => p is { Kind: "WaterTemperature", Turned: false } && p.Value == document.Water.Temp.Value) > 0 && read.Brief.Count(b => b.Field == WingBriefField.WaterTemperature) > 0))
                wrong.Add($"\"{sentence}\": the water is {document.Water.Temp.Value}");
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
