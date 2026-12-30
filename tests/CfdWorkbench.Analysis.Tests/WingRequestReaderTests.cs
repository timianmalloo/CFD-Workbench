using CfdWorkbench.Analysis.WingDesign;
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
            Equal(new WingRoundingRequest(true, false, null, "Tip must be rounded at leading edge, can be rounded at trailing edge as well"), request.Rounding);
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
                ("tip chord no more than 20 % of the root chord", "TipChordRatio AtMost 20")
            })
                Equal(expected, Limits(text), text);
        });
        Check("CouncilLimits_RoundingWords", () =>
        {
            Equal((true, true, (double?)null), Rounding("the tip must be rounded"));
            Equal((true, true, (double?)4), Rounding("rounded tip with a corner radius of 4 mm"));
            Equal((false, true, (double?)null), Rounding("tip rounded at the trailing edge"));
            Equal(null, WingRequestReader.Read("the tip must not be rounded").Rounding);
            Equal(null, WingRequestReader.Read("round the numbers").Rounding);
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

    private static string Speeds(string text) => string.Join(' ', WingRequestReader.Read(text).Speeds.Select(s => FormattableString.Invariant($"{s.SpeedKn}{(s.Stated ? 's' : 'a')}")));
    private static string Limits(string text) => string.Join('|', WingRequestReader.Read(text).Limits.Select(l => FormattableString.Invariant($"{l.Kind} {l.Relation} {l.Value}")));
    private static (bool, bool, double?)? Rounding(string text) => WingRequestReader.Read(text).Rounding is { } r ? (r.Leading, r.Trailing, r.MinRadiusMm) : null;
}
