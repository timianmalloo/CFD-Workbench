using CfdWorkbench.Analysis.WingDesign;
using CfdWorkbench.Core;
using CfdWorkbench.Core.Studio;
using static CfdWorkbench.Analysis.Tests.AnalysisChecks;

namespace CfdWorkbench.Analysis.Tests;

/// <summary>What the approved text of a request says that Workbench can measure (CN r4, step A).</summary>
internal static class WingRequestReaderTests
{
    /// <summary>The lines of the human's request of December 30 that hold a number or name a corner, unchanged.</summary>
    internal const string Canonical = """
        Create a wing for wing foiling with the following focus:
        - Wave riding (waist high to double overhead waves as goal)
        - 90kg rider (advanced rider)
        - assume default board is 85L and 22 degree Celsius sea water (maui) - board, wing and additional components weight less than 8kg
        - wind range 15kts to 25kts
        - foiling velocity range 10kts to 20kts
        - optimize for the following
          - low stall speed
          - maneuverability (roll and carve radius for tight radius wave riding and bump linking)
          - keep total span under 950mm and root chord around 115mm
          - keep AR above 8.5 but no more than 11
          - target surface area between 700cm2 and 900 cm2 the smaller the better

        - I want you to focus on an optimized foil section first then the outline - 3 phase foil section, optimize for low end lift at root and then stability and efficiency out towards the tip

        - I want tapered outline with tip chord less than 20% of root chord
            - trailing edge can taper in from root then inflect to be straighter to tip

        - Tip must be rounded at leading edge, can be rounded at trailing edge as well

        - I want a polyhedral or gull wing spanwise bend to minimize effects of ventilation during tip breaches
        """;

    internal static void Run()
    {
        Check("CouncilSpeeds_TypedAreMeasuredAsTyped", () =>
        {
            Equal("10s 15a 20s", Speeds(Canonical));
            Equal("12s 18s 24s", Speeds("Fly it at 12, 18 and 24 kn"));
            Equal("8s 13a 18s", Speeds("speeds 8-18 knots"));
            Equal("9.5s", Speeds("cruise 9.5 kn"));
            Equal("1s 10s 15s 20s", Speeds("Fly it at 1, 10, 15 and 20 kn"));
            Equal("8s 10s 12s 14s 16s 18s", Speeds("speeds 8, 10, 12, 14, 16, and 18 knots"));
            Equal("8s 12s 16s 20s", Speeds("8kn/12kn/16kn/20kn"));
            Equal("10s 15s 20s", Speeds("10,15,20 kn"));
            Equal("10s 15a 20s", Speeds("speeds 10..20 kn"));
            Equal("", Speeds("a wing for waves"));
        });
        Check("CouncilSpeeds_AddedAndWindAreNamed", () =>
        {
            var request = WingRequestReader.Read(Canonical);
            Equal("10kts to 20kts", request.Speeds[0].Quote);
            Equal(null, request.Speeds[1].Quote);
            Equal(false, request.Speeds.Any(s => s.SpeedKn == 25));
            Equal(true, request.NotChecked.Contains("wind range 15kts to 25kts"));
            Equal("12s 16a 20s", Speeds("15 kts of wind, foiling at 12 to 20 kn"));
        });
        Check("CouncilLimits_CanonicalPrompt", () =>
        {
            var request = WingRequestReader.Read(Canonical);
            Equal("Span Below 950|RootChord About 115|AspectRatio Above 8.5|AspectRatio AtMost 11|Area AtLeast 700|Area AtMost 900|TipChordRatio Below 20", Limits(Canonical));
            Equal(new WingRoundingRequest(true, false, null, null, "Tip must be rounded at leading edge, can be rounded at trailing edge as well"), request.Rounding);
            Equal(3, request.NotChecked.Count, string.Join(" / ", request.NotChecked));
            foreach (string open in new[] { "85L", "wind range", "3 phase" })
                Equal(true, request.NotChecked.Any(line => line.Contains(open, StringComparison.Ordinal)), open);
        });
        Check("CouncilLimits_WordsDecideTheComparison", () =>
        {
            foreach (var (text, expected) in new[]
            {
                ("span of at most 900 mm", "Span AtMost 900"), ("max span 90 cm", "Span AtMost 900"), ("span must not exceed 0.9 m", "Span AtMost 900"),
                ("under 900 mm span", "Span Below 900"), ("span 900 mm", "Span About 900"), ("span <= 900 mm", "Span AtMost 900"),
                ("aspect ratio between 8 and 10", "AspectRatio AtLeast 8|AspectRatio AtMost 10"), ("AR 8 to 10", "AspectRatio AtLeast 8|AspectRatio AtMost 10"),
                ("aspect ratio no less than 9", "AspectRatio AtLeast 9"), ("area 700 to 900 cm2", "Area AtLeast 700|Area AtMost 900"),
                ("area at least 0.08 m2", "Area AtLeast 800"), ("tip chord below 25 mm", "TipChord Below 25"),
                ("tip chord no more than 20 % of the root chord", "TipChordRatio AtMost 20"),
                ("tip chord under 20% and span under 950 mm", "TipChordRatio Below 20|Span Below 950"), ("tip chord under 20 %, root chord 115 mm", "TipChordRatio Below 20|RootChord About 115")
            })
                Equal(expected, Limits(text), text);
        });
        Check("CouncilLimits_EachEndKeepsItsUnit", () =>
        {
            foreach (var (text, expected) in new[]
            {
                ("Span between 0.95 m and 1000 mm", "Span AtLeast 950|Span AtMost 1000"), ("span 95 cm to 1 m", "Span AtLeast 950|Span AtMost 1000"),
                ("span between 1000 mm and 0.95 m", "Span AtLeast 950|Span AtMost 1000"), ("area 0.07 m2 to 900 cm2", "Area AtLeast 700|Area AtMost 900"),
                ("area 700 cm² – 0.09 m²", "Area AtLeast 700|Area AtMost 900"), ("tip chord 2 cm-25 mm", "TipChord AtLeast 20|TipChord AtMost 25"), ("span 900..950 mm", "Span AtLeast 900|Span AtMost 950"),
                ("0.95 m to 1000 mm span", "Span AtLeast 950|Span AtMost 1000"), ("700 to 900 cm2 area", "Area AtLeast 700|Area AtMost 900"),
                ("root 115 mm, 900 to 950 mm span", "Span AtLeast 900|Span AtMost 950"),
                ("span 0.95 m to 1.05", "Span AtLeast 950|Span AtMost 1050"), ("span between 0.95 m and 1.05, rounded tip", "Span AtLeast 950|Span AtMost 1050"),
                ("span above 0.9 m but under 950 mm", "Span Above 900|Span Below 950"), ("span above 900 but under 950 mm", "Span Above 900|Span Below 950"),
                ("area at least 700 cm2 and at most 900", "Area AtLeast 700|Area AtMost 900"), ("area above 700 and below 900 cm2", "Area Above 700|Area Below 900"),
                ("above 900 and below 950 mm span", "Span Above 900|Span Below 950"),
                ("tip chord between 15 and 20 % of the root chord", "TipChordRatio AtLeast 15|TipChordRatio AtMost 20"),
                ("tip chord above 15 but under 20 % of the root chord", "TipChordRatio Above 15|TipChordRatio Below 20"),
                ("span 0.95 m and 10 to 20 kn", "Span About 950"), ("span 0.95 m to 3 stations", "Span About 950"), ("span under 0.95 m - 90 kg rider", "Span Below 950")
            })
                Equal(expected, Limits(text), text);
        });
        Check("CouncilLimits_ComparisonAfterTheValue", () =>
        {
            foreach (var (text, expected) in new[]
            {
                ("span 1.05 m max", "Span AtMost 1050"), ("span 950 mm maximum, 10 to 20 kn", "Span AtMost 950"), ("span 950mm (max), AR 9", "Span AtMost 950|AspectRatio About 9"),
                ("span 950 mm, max", "Span AtMost 950"), ("span 950 mm at most", "Span AtMost 950"), ("span 950 mm or less", "Span AtMost 950"),
                ("area 700 cm2 min", "Area AtLeast 700"), ("area 700 cm2 minimum", "Area AtLeast 700"), ("area 700 cm2 at least", "Area AtLeast 700"), ("AR 9 or more", "AspectRatio AtLeast 9"),
                ("area 700 cm2 min, 900 cm2 max", "Area AtLeast 700|Area AtMost 900"), ("area 700 cm2 or more and 900 cm2 or less", "Area AtLeast 700|Area AtMost 900"),
                ("950 mm max span", "Span AtMost 950"), ("950 mm span max, 700 cm2 minimum surface area", "Span AtMost 950|Area AtLeast 700"), ("950 mm span or less, AR 9", "Span AtMost 950|AspectRatio About 9"),
                ("tip chord 20 % max", "TipChordRatio AtMost 20"), ("tip chord 20 % max of the root chord", "TipChordRatio AtMost 20"), ("tip chord 20 % of root chord max", "TipChordRatio AtMost 20"),
                ("tip chord 20 % of the root or less", "TipChordRatio AtMost 20"), ("root chord 115 mm max, 950 mm span", "RootChord AtMost 115|Span About 950"),
                // The word belongs to what comes after the comma.
                ("span 950 mm, max root chord 120 mm", "Span About 950|RootChord AtMost 120"), ("root chord 115 mm, max 950 mm span", "RootChord About 115|Span AtMost 950"),
                ("span 950 mm, at least 3 stations", "Span About 950"), ("max span 950 mm, min area 700 cm2", "Span AtMost 950|Area AtLeast 700"), ("max span 950 mm or less", "Span AtMost 950")
            })
                Equal(expected, Limits(text), text);
            foreach (string text in new[] { "span 950 mm max root chord 120 mm", "root chord 115 mm max 950 mm span", "max span 950 mm or more", "area 700 cm2 min 900 cm2 max" }) Refused(text, text);
            Equal("L T", Rounding("rounded tip, 4 mm radius max"));
            Equal("L T", Rounding("rounded tip with a radius of 4 mm or less"));
            Equal("L>=4 T>=4", Rounding("rounded tip, radius 4 mm minimum"));
        });
        // Lines of the earlier prompts of the human, as they stand in the Studio tests.
        Check("CouncilRequest_EarlierPromptsAreRead", () =>
        {
            const string bump = """
                create a new foil for wingfoiling in free-ride (bump and jump) and wave-riding
                - 90KG rider
                - wind speeds 12kts-30kts
                - board/foil speeds (when at foil) 8kts to 20+ kts
                - cavitation speed ~30kts
                - Limit span to under 950mm
                - AR > 8
                - Area in range of 600-800 cm2
                """;
            Equal("8s 14a 20s", Speeds(bump));
            Equal("Span Below 950|AspectRatio Above 8|Area AtLeast 600|Area AtMost 800", Limits(bump));
            Equal("wind speeds 12kts-30kts|cavitation speed ~30kts", string.Join('|', WingRequestReader.Read(bump).NotChecked));
            Equal("8s 14a 20s", Speeds("90KG rider, 8kts to 20+ kts, cavitation ~30kts"));
            Equal("10s 15a 20s", Speeds("10 to 20 kn, 30 kn cavitation"));
            Equal("10s 15a 20s", Speeds("foiling 10 to 20 kn, 25 kn of wind"));
            Equal("", Speeds("15 kn to 25 kn of wind"));
            Equal("TipChordRatio Below 50", Limits("I want tapered outline with tip chord less than 50% of max chord"));
            Equal("Span AtMost 950", Limits("90 kg advanced wingfoil-surf brief with a 950 mm span cap."));
            foreach (string text in new[] { "limit span to 950 mm", "span limit 950 mm", "span capped at 950 mm", "span within 950 mm", "upper bound of the span 950 mm" }) Equal("Span AtMost 950", Limits(text), text);
            foreach (string text in new[] { "span capped at 950 mm or more", "lower bound of the span 900 mm" }) Refused(text, text);
            Equal("22 LoadOrWater", string.Join('|', WingRequestReader.Read("water at 22 °C, about 1024 kg/m3").Numbers.Where(n => n.Use == WingNumberUse.LoadOrWater).Select(n => n.Text + " " + n.Use)));
            Equal("", Limits("narrow the trailing edge at mid-span by 2 mm"));
            WingRequestReader.Read("90kg rider in sea water at 0,000001 °C");
        });
        // No comparison is turned round, and none is dropped: a word that nothing used refuses the line.
        Check("CouncilLimits_EveryComparisonIsHeard", () =>
        {
            foreach (var (text, expected) in new[]
            {
                ("span not under 900 mm", "Span AtLeast 900"), ("span must not be over 950 mm", "Span AtMost 950"), ("span cannot exceed 950 mm", "Span AtMost 950"),
                ("span can't exceed 950 mm", "Span AtMost 950"), ("span no larger than 950 mm", "Span AtMost 950"), ("span no smaller than 900 mm", "Span AtLeast 900"),
                ("span never below 900 mm", "Span AtLeast 900"), ("span less than or equal to 950 mm", "Span AtMost 950"), ("span greater than or equal to 900 mm", "Span AtLeast 900"),
                ("maximum allowed span 950 mm", "Span AtMost 950"), ("span at the most 950 mm", "Span AtMost 950"), ("span shorter than 950 mm", "Span Below 950"),
                ("span exceeding 900 mm", "Span Above 900"), ("span 950 mm or lower", "Span AtMost 950"), ("AR no lower than 8", "AspectRatio AtLeast 8"), ("AR not above 11", "AspectRatio AtMost 11"),
                ("tip chord not over 20 % of the root chord", "TipChordRatio AtMost 20"), ("area not below 700 cm2", "Area AtLeast 700"), ("not over 950 mm span", "Span AtMost 950"),
                ("span shall not be less than 900 mm nor more than 950 mm", "Span AtLeast 900|Span AtMost 950"), ("min. AR 9", "AspectRatio AtLeast 9"), ("span max. 950 mm", "Span AtMost 950"),
                ("span 950 mm max. Area 800 cm2", "Span AtMost 950|Area About 800"), ("span 950 mm, not more", "Span AtMost 950"), ("area 700 cm2, no less", "Area AtLeast 700"),
                ("wing span 950 mm, stabilizer span under 400 mm", "Span About 950"),
                // The value belongs to the name before it.
                ("span 950 mm, depth 0.25 m max", "Span About 950"), ("span 950 mm, max 0.25 m depth", "Span About 950"), ("span 950 mm, mast 75 cm max", "Span About 950"),
                ("span 950 mm, waves 2 m max", "Span About 950"), ("depth 0.25 m max, span 950 mm", "Span About 950"), ("0.25 m depth, 950 mm span", "Span About 950")
            })
                Equal(expected, Limits(text), text);
            foreach (string text in new[] { "span should not be 950 mm", "span 950 mm wide max", "max span at least 900 mm", "rounded tip, radius limit 4 mm",
                "rounded tip with a 4 mm radius at the leading edge and a radius of at most 2 mm at the trailing edge" }) Refused(text, text);
            foreach (string text in new[] { "rounded tip, maximum radius 4 mm", "rounded tip, max tip radius of 4 mm", "rounded tip, radius must not exceed 4 mm", "rounded tip, radius no larger than 4 mm", "rounded tip, no larger than 4 mm radius" })
            {
                Equal("L T", Rounding(text), text);
                Equal(text, string.Join('|', WingRequestReader.Read(text).NotChecked));
            }
            foreach (string text in new[] { "rounded tip, minimum radius 4 mm", "rounded tip, radius no less than 4 mm", "rounded tip, radius not under 4 mm" }) Equal("L>=4 T>=4", Rounding(text), text);
        });
        // One range in mm for both forms of a tip chord.
        Check("CouncilLimits_TipRangeIsOne", () =>
        {
            Refused("root chord 200 mm\ntip chord 4 mm", "tip chord 4 mm");
            Refused("root chord 200 mm\ntip chord 2 % of the root chord", "tip chord 2 % of the root chord");
            Refused("tip chord 2 % of the root chord\nroot chord 200 mm", "tip chord 2 % of the root chord");
            Refused("root chord 300 mm\ntip chord 60 % of the root chord", "tip chord 60 % of the root chord");
            Equal("RootChord About 200|TipChordRatio About 3", Limits("root chord 200 mm\ntip chord 3 % of the root chord"));
            Equal("RootChord About 200|TipChord About 6", Limits("root chord 200 mm\ntip chord 6 mm"));
        });
        Check("CouncilLimits_ValueBeforeItsName", () =>
        {
            foreach (var (text, expected) in new[]
            {
                ("root chord 115 mm, 950 mm span", "RootChord About 115|Span About 950"), ("root chord 115 mm and 950 mm span", "RootChord About 115|Span About 950"),
                ("115 mm root chord, 950 mm span", "RootChord About 115|Span About 950"), ("950 mm span and 115 mm root chord.", "Span About 950|RootChord About 115"),
                ("950 mm span with 115 mm root chord", "Span About 950|RootChord About 115"), ("root chord 115 mm span 950 mm", "RootChord About 115|Span About 950"),
                ("root chord under 120 mm and under 950 mm span", "RootChord Below 120|Span Below 950"),
                ("root chord between 110 and 120 mm and 950 mm span", "RootChord AtLeast 110|RootChord AtMost 120|Span About 950"),
                ("root chord 115 mm, 900 to 950 mm span, AR 9", "RootChord About 115|Span AtLeast 900|Span AtMost 950|AspectRatio About 9"),
                ("AR 9 to 11 and 950 mm span", "AspectRatio AtLeast 9|AspectRatio AtMost 11|Span About 950"), ("AR 9 and 950 mm span", "AspectRatio About 9|Span About 950"),
                ("tip chord under 20 % of the root chord, 950 mm span", "TipChordRatio Below 20|Span About 950"),
                ("root 115 mm and 950 mm span", "Span About 950"), ("root under 120 mm and under 950 mm span", "Span Below 950"),
                ("max 950 mm span, 800 cm2 area, 9 AR", "Span AtMost 950|Area About 800|AspectRatio About 9"),
                ("tip chord 20 mm and 4 mm radius", "TipChord About 20"), ("tip chord 20 mm radius 4 mm", "TipChord About 20")
            })
                Equal(expected, Limits(text), text);
            Equal("L>=4 T>=4", Rounding("rounded tip, tip chord 20 mm, 4 mm radius"));
        });
        Check("CouncilRequest_CommaNotation", () =>
        {
            foreach (var (text, expected) in new[]
            {
                ("span 0,95 m", "Span About 950"), ("span under 1,05 m", "Span Below 1050"), ("span under 1,000 mm", "Span Below 1000"),
                ("span between 0,9 and 0,95 m", "Span AtLeast 900|Span AtMost 950"), ("span between 0,95 m and 1000 mm", "Span AtLeast 950|Span AtMost 1000"),
                ("span 1,000 to 1,100 mm", "Span AtLeast 1000|Span AtMost 1100"), ("span 1,000 mm to 1,100", "Span AtLeast 1000|Span AtMost 1100"),
                ("span 0,950 m", "Span About 950"), ("area at most 1,200 cm2", "Area AtMost 1200"), ("area at least 0,08 m2", "Area AtLeast 800"),
                ("span under 1,000 mm, AR 8.5 to 11", "Span Below 1000|AspectRatio AtLeast 8.5|AspectRatio AtMost 11")
            })
                Equal(expected, Limits(text), text);
            Equal("L>=0.5 T>=0.5", Rounding("rounded tip with a 0,5 mm radius"));
            // The decimal comma of one number settles the short part of another.
            Equal("L>=1.5 T>=1.5", Rounding("span under 0,95 m\nrounded tip with a 1,5 mm radius"));
            var request = WingRequestReader.Read("22,5 °C sea water, span under 0,95 m");
            Equal("9.5s", Speeds("cruise 9,5 kn"));
            Equal("9.5s 14.75a 20s", Speeds("speeds 9,5 to 20 kn"));
            Equal("9.5s 14.5a 19.5s", Speeds("speeds 9,5 and 19,5 kn, 6,5 kg kit"));
            Equal("6,5 LoadOrWater", string.Join('|', WingRequestReader.Read("6,5 kg kit").Numbers.Select(n => n.Text + " " + n.Use)));
            Equal("22,5 LoadOrWater|0,95 Limit", string.Join('|', request.Numbers.Select(n => n.Text + " " + n.Use)));
            Equal("22,5 °C sea water, span under 0,95 m", request.Limits[0].Quote);
        });
        Check("CouncilRequest_NoNumberIsCut", () =>
        {
            foreach (var (text, expected) in new[]
            {
                ("maximum span ,700 m", "Span AtMost 700"), ("maximum span .700 m", "Span AtMost 700"), ("span <,700 m", "Span Below 700"),
                ("span between ,7 m and ,95 m", "Span AtLeast 700|Span AtMost 950"), ("span .7 to .95 m", "Span AtLeast 700|Span AtMost 950"), ("90kg rider,950 mm span", "Span About 950")
            })
                Equal(expected, Limits(text), text);
            // The comma is a decimal in one line and a thousands mark in the other.
            Refused("maximum span ,700 m; area under 1,000 cm2; 10 to 20 kn", "area under 1,000 cm2");
            foreach (string text in new[] { "AR ,9", "span ,,700 m", "span 900 ,950 mm", "area under 1 200 cm2", "span 1'050 mm", "span 1/2 m", "span 1½ m", "span ½ m" }) Refused(text, text);
        });
        // A factor of ten is refused for the usual value of each quantity, save where it is named here with what is read.
        Check("CouncilRequest_ImplausibleValueIsRefused", () =>
        {
            foreach (var (words, usual, inside) in new[]
            {
                ("span under {0} mm", 950.0, ""), ("span under {0} m", 0.95, ""), ("area at least {0} cm2", 800.0, ""), ("area at least {0} m2", 0.08, ""),
                ("AR above {0}", 9.0, ""), ("root chord {0} mm", 115.0, ""), ("tip chord under {0} mm", 25.0, ""),
                ("rounded tip with a {0} mm radius", 4.0, "0.4 40"), ("tip chord under {0} % of the root chord", 20.0, "2"),
                ("speeds {0} kn", 15.0, "1.5"), ("{0} kg rider", 90.0, "0.9 9"), ("water {0} °C", 22.0, "0.022 0.22 2.2"),
                ("depth {0} m", 0.45, ""), ("root thickness {0} %", 12.0, "")
            })
                foreach (double factor in new[] { 0.001, 0.01, 0.1, 1, 10, 100, 1000 })
                {
                    string number = Math.Round(usual * factor, 9).ToString("0.#########", System.Globalization.CultureInfo.InvariantCulture);
                    string text = words.Replace("{0}", number, StringComparison.Ordinal);
                    if (factor == 1 || inside.Split(' ').Contains(number)) WingRequestReader.Read(text);
                    else Refused(text, text);
                }
            // The usual value of a quantity is not the only real one. Beside these, a slip of ten stays inside, and the consent card is the second net.
            foreach (string text in new[] { "area 3000 cm2", "tip chord 10 mm", "tip chord 100 mm", "root chord 40 mm", "speeds 3 kn", "depth 0.1 m" }) WingRequestReader.Read(text);
            string reason = Refused("span 700 m", "span 700 m");
            Equal(true, reason.EndsWith("A span of 700000 mm is outside 350 to 2200 mm: check the unit.", StringComparison.Ordinal), reason);
            // Every quantity that can become a limit has a range.
            foreach (WingLimitKind kind in Enum.GetValues<WingLimitKind>()) Equal(true, WingRequestReader.Ranges.Any(r => r.Limit == kind), kind.ToString());
            // Things that are counted are no aspect ratio.
            Equal("AspectRatio About 9", Limits("AR 9, 2 wings"));
        });
        Check("CouncilSpeeds_LabelledNumberIsNoSpeed", () =>
        {
            Equal("10s 15a 20s", Speeds("AR 9, 10 to 20 kn"));
            Equal("AspectRatio About 9", Limits("AR 9, 10 to 20 kn"));
            Equal("12s 16a 20s", Speeds("aspect ratio between 8 and 10, 12 to 20 kn"));
            Equal("AspectRatio AtLeast 8|AspectRatio AtMost 10", Limits("aspect ratio between 8 and 10, 12 to 20 kn"));
            Equal("10s 15s 20s", Speeds("AR at least 9, 10, 15 and 20 kn"));
            Equal("AspectRatio AtLeast 9", Limits("AR at least 9, 10, 15 and 20 kn"));
            Equal("10s 15a 20s", Speeds("rider 90, 10 to 20 kn"));
            Equal("10s 15a 20s", Speeds("NACA 0012, 10 to 20 kn"));
            Equal("10s 15a 20s", Speeds("water 22, 10 to 20 kn"));
            Equal("rider 90, 10 to 20 kn", string.Join('|', WingRequestReader.Read("rider 90, 10 to 20 kn").NotChecked));
            Equal("10s 15s 20s", Speeds("speeds 10, 15, 20 kn"));
        });
        Check("CouncilRounding_RadiusUnitsAndRanges", () =>
        {
            Equal("L>=2 T>=2", Rounding("rounded tip with a 0.2 cm radius"));
            Equal("L>=2 T>=2", Rounding("rounded tip with a radius of 2 to 4 mm"));
            Equal("L>=2 T>=2", Rounding("rounded tip with a 0.2 cm to 4 mm radius"));
            Equal("L>=1 T>=1", Rounding("rounded tip, radius between 1 mm and 0.4 cm"));
            // The upper end is no least radius, so its line stands in the list.
            Equal("rounded tip with a radius of 2 to 4 mm", string.Join('|', WingRequestReader.Read("rounded tip with a radius of 2 to 4 mm").NotChecked));
        });
        Check("CouncilLimits_RoundingWords", () =>
        {
            Equal("L T", Rounding("the tip must be rounded"));
            Equal("L>=4 T>=4", Rounding("rounded tip with a corner radius of 4 mm"));
            Equal("T", Rounding("tip rounded at the trailing edge"));
            Equal("L>=4 (T>=1)", Rounding("Tip must be rounded at leading edge with a 4 mm radius, can be rounded at trailing edge with a 1 mm radius"));
            Equal("L>=4 T>=1", Rounding("round the tip with a 4 mm radius at the leading edge and a 1 mm radius at the trailing edge"));
            Equal("L>=4 (T>=1)", Rounding("Tip must be rounded at leading edge with a 4 mm radius\nTip can be rounded at trailing edge with a 1 mm radius"));
            Equal("L>=4", Rounding("tip rounded at the leading edge, 4 mm radius\ntip rounded at the leading edge, 3 mm radius"));
            Equal("L T", Rounding("rounded tip, radius under 5 mm"));
            Equal(null, WingRequestReader.Read("the tip must not be rounded").Rounding);
            Equal(null, WingRequestReader.Read("round the numbers").Rounding);
        });
        Check("CouncilRequest_NoNumberVanishes", () =>
        {
            string[] requests =
            [
                Canonical,
                "Fly it at 1, 10, 15 and 20 kn, span under 900 mm, NACA 0012 at the root, 3 stations",
                "85 kg rider, 6 kg kit, 18 °C lake water, speeds 9.5/14/19.5 kn, AR 8 to 10",
                "area 750 cm2 or 800 cm2 or 850 cm2, 12 kn",
                "wind 12 to 18 kn, foil speed 10 to 22 kn, 4 mm radius on the mast, tip rounded",
                "tip chord less than 20% of root chord of 115mm, 2 wings, 14 m/s gusts",
                "span 950, root 115\n8 and 16 kn",
                "tip rounded at the leading edge with radius .5 mm, 10 kn to 20 kn, twist -1.5 degrees, version 1.2.3",
                "between 700cm2 and 900 cm2 surface area, 0.08 m2, AR above 8.5, at 10 to 20 kn",
                "10kn 20kn 30 000 hours, span 0.9 m max 1 m or 2 m",
                "no numbers at all"
            ];
            foreach (string text in requests)
            {
                var request = WingRequestReader.Read(text);
                // Counted here without the reader: runs of digits and points, less the 2 of a square unit.
                var seen = System.Text.RegularExpressions.Regex.Matches(System.Text.RegularExpressions.Regex.Replace(text, @"(?<=[cm]?m)2\b", " "), @"[\d.]*\d").Select(m => m.Value).ToArray();
                Equal(string.Join('|', seen), string.Join('|', request.Numbers.Select(n => n.Text)), text);
                double[] Of(WingNumberUse use) => request.Numbers.Where(n => n.Use == use).Select(n => double.Parse(n.Text, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
                Equal(true, Of(WingNumberUse.Speed).ToHashSet().SetEquals(request.Speeds.Where(s => s.Stated).Select(s => s.SpeedKn)), "speeds of: " + text);
                Equal(request.Limits.Count, Of(WingNumberUse.Limit).Length, "limits of: " + text);
                foreach (var open in request.Numbers.Where(n => n.Use == WingNumberUse.NotChecked))
                    Equal(true, request.NotChecked.Any(line => line.Contains(open.Text, StringComparison.Ordinal)), open.Text + " of: " + text);
            }
        });
        Check("CouncilRequest_UnreadableIsRefusedByName", () =>
        {
            foreach (var (text, words) in new[]
            {
                ("fine line\nspan 1,000 m", "span 1,000 m"), ("rounded tip with a 1,5 mm radius", "rounded tip with a 1,5 mm radius"), ("cruise 9,25 kn", "cruise 9,25 kn"),
                // English writes a list like this too.
                ("speeds 8,9 and 10 kn", "speeds 8,9 and 10 kn"), ("span 1,000 mm\ncruise 9,5 kn", "span 1,000 mm"),
                // The value belongs to the name before it as well as to the one after it.
                ("115 mm root chord 950 mm", "115 mm root chord 950 mm"), ("span 950 mm root chord", "span 950 mm root chord"), ("root chord 115 mm to 20 mm tip chord", "root chord 115 mm to 20 mm tip chord"),
                ("900 cm2 surface area 0.08 m2", "900 cm2 surface area 0.08 m2"),
                // A comma has one meaning in one text, and beside a decimal comma a point can be a thousands mark.
                ("rounded tip with a 1,5 mm radius\nspan 1,500 mm", "rounded tip with a 1,5 mm radius"), ("span 0,95 m\nroot chord 1,150 mm", "root chord 1,150 mm"),
                ("tip chord 0,02 m\nspan under 1.000 mm", "span under 1.000 mm"), ("AR 8,5 to 11", "AR 8,5 to 11"), ("10,20 kn", "10,20 kn"), ("AR 9,10 to 20 kn", "AR 9,10 to 20 kn"),
                ("30,000 hours", "30,000 hours"), ("6,25 kg kit", "6,25 kg kit"), ("root chord 115 to 20 mm", "root chord 115 to 20 mm"), ("span between 950 and 1 m", "span between 950 and 1 m"),
                ("rounded tip with a 4 mm and 1 mm radius", "rounded tip with a 4 mm and 1 mm radius"),
                ("speeds 0, 10 and 20 kn", "speeds 0, 10 and 20 kn"), ("speeds 10, 20 and 120 kn", "speeds 10, 20 and 120 kn"),
                ("AR 9 and 10 to 20 kn", "AR 9 and 10 to 20 kn"),
                ("span 950, root 115, 8 and 16 kn", "span 950, root 115, 8 and 16 kn"), ("rounded tip with a 4 mm radius or a 1 mm radius", "rounded tip with a 4 mm radius or a 1 mm radius")
            })
            {
                try { WingRequestReader.Read(text); }
                catch (ContractError error)
                {
                    Equal(WingRequestReader.UnreadableCode, error.Code, text);
                    Equal(true, error.Reason!.Contains('"' + words + '"', StringComparison.Ordinal), error.Reason);
                    continue;
                }
                throw new InvalidOperationException("An unreadable request was accepted: " + text);
            }
        });
        Check("CouncilLimits_AgreeWithTheExtractor", () =>
        {
            foreach (string text in new[] { Canonical, "max span 1050 mm, AR 8 to 10", "span under 900 mm\naspect ratio between 9 and 12", "span 0.95 m" })
            {
                var read = WingRequestReader.Read(text).Limits;
                var document = StudioBriefExtractor.ExtractFromPlainText(text).Document;
                Equal(true, document.FindConstraint("max_span")!.Quantity!.TryToMeters(out double span), text);
                Equal(true, Math.Abs(span * 1000 - read.Single(l => l.Kind == WingLimitKind.Span).Value) < 1e-9, text + " span");
                Equal(string.Join(",", document.Envelope.Where(c => c.Key == "target_ar").Select(c => c.Quantity!.Value)),
                    string.Join(",", read.Where(l => l.Kind == WingLimitKind.AspectRatio).Select(l => l.Value)), text + " aspect ratio");
            }
        });
    }

    private static string Refused(string text, string line)
    {
        try { WingRequestReader.Read(text); }
        catch (ContractError error)
        {
            Equal(WingRequestReader.UnreadableCode, error.Code, text);
            Equal(true, error.Reason!.Contains('"' + line + '"', StringComparison.Ordinal), error.Reason);
            return error.Reason;
        }
        throw new InvalidOperationException("An unreadable request was accepted: " + text);
    }

    private static string Speeds(string text) => string.Join(' ', WingRequestReader.Read(text).Speeds.Select(s => FormattableString.Invariant($"{s.SpeedKn}{(s.Stated ? 's' : 'a')}")));
    private static string Limits(string text) => string.Join('|', WingRequestReader.Read(text).Limits.Select(l => FormattableString.Invariant($"{l.Kind} {l.Relation} {l.Value}")));
    private static string Rounding(string text)
    {
        var r = WingRequestReader.Read(text).Rounding!;
        string Edge(string name, bool required, double? least)
        {
            string words = name + (least is { } mm ? FormattableString.Invariant($">={mm}") : "");
            return required ? words : least is null ? "" : "(" + words + ")";
        }
        return (Edge("L", r.Leading, r.LeadingMinMm) + " " + Edge("T", r.Trailing, r.TrailingMinMm)).Trim();
    }
}
