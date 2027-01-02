using CfdWorkbench.Core;
using CfdWorkbench.Core.Studio;
using CfdWorkbench.Core.WingDesign;
using Xunit;

namespace CfdWorkbench.Core.Tests;

/// <summary>Heights along the span in words (FR-369): what is read of a sentence, the wing that is built of it, and what a check says of a wrong one.</summary>
public class WingHeightTests
{
    private const string LongForm = """
        Height along the span, seen from the front. Height of the leading edge above the root, in % of the half span.
        Position in % of the half span, 0 = root, 100 = tip. Both sides are the same.
        - root: 0, level
        - 50 %: +2, the crest
        - 75 %: -1, the trough
        - tip: 0
        Curve: smooth, with the crest and the trough exactly at those positions and no other bumps.
        These heights are requirements: within 0.2 % in height and 2 % in position.
        State the heights that your wing really has at 0, 25, 50, 75 and 100 %.
        """;
    private const string Example = "crest +2 % at 50 %, trough -1 % at 75 %, tip 0";

    /// <summary>The sentence, and what is read: the points and "straight", "no" when it states no height, or "?" and a part of the answer.</summary>
    private static readonly (string Words, string Read)[] Sentences =
    [
        // The proposal's own forms.
        ("gull: 0 root, +2 % at 50 %, -1 % at 75 %, 0 tip, smooth", "+2 % at 50 %, -1 % at 75 %, tip 0"),
        ("gull: 0 root, +2 % at 50 %, -1 % at 75 %, 0 tip (of half span), smooth", "+2 % at 50 %, -1 % at 75 %, tip 0"),
        (LongForm, Example),
        (LongForm.Replace("Curve: smooth, with the crest and the trough exactly at those positions and no other bumps.", "Curve: straight panels, with corners at 50 % and 75 %."), Example + ", straight"),
        // Sentences.
        ("a gull wing with its crest 3 % high at 40 % of the half span and the tips 4 % below the root", "crest +3 % at 40 %, tip -4 %"),
        ("crest of 20 mm at 180 mm from the root", "crest +20 mm at 180 mm, tip -32 mm"),
        ("a gull with a crest of 20 mm at 180 mm from the root and the tips 15 mm below the root", "crest +20 mm at 180 mm, tip -15 mm"),
        ("a gull wing that rises 3 % at 30 % and then falls to -2 % at the tip", "+3 % at 30 %, tip -2 %"),
        ("gull wing, crest at 40 %, 3 % high, tips level with the root", "crest +3 % at 40 %, tip 0"),
        ("crest +4 % at 35 %, trough -2 % at 80 %, tip +1 %", "crest +4 % at 35 %, trough -2 % at 80 %, tip +1 %"),
        ("A gull wing. The crest is 3.5 % at 45 %, the tip drops 5 % below the root.", "crest +3.5 % at 45 %, tip -5 %"),
        ("eine 2,5 % gull", "crest +2.5 % at 30 %, tip -4 %"),
        ("a 3 % gull", "crest +3 % at 30 %, tip -4.8 %"),
        ("a gull wing, 3 % high, tips 2 % below the root", "crest +3 % at 30 %, tip -2 %"),
        ("gull wing with the crest at 40 %", "crest +5 % at 40 %, tip -8 %"),
        ("gull wing with tips 4 % below the root", "crest +5 % at 30 %, tip -4 %"),
        ("two crests of 2 % at 25 % and 75 % with a trough of -1 % at 50 %, tips at the height of the root", "crest +2 % at 25 %, crest +2 % at 75 %, trough -1 % at 50 %, tip 0"),
        ("crest 2 % at 50 %, a trough of 1 % at 75 %, tip 0", Example),
        ("polyhedral wing: +2 % at 50 %, -1 % at 75 %, tip 0", "+2 % at 50 %, -1 % at 75 %, tip 0, straight"),
        ("straight panels, crest +3 % at 40 %, tip -2 %", "crest +3 % at 40 %, tip -2 %, straight"),
        ("a wing with its tips 30 mm below the root", "tip -30 mm"),
        ("drooped tips, 6 % below the root", "tip -6 %"),
        ("dihedral with the tips 5 % above the root", "tip +5 %"),
        ("gull +2 at 50, -1 at 75, tip 0", "+2 % at 50 %, -1 % at 75 %, tip 0"),
        ("gull wing, crest 2 cm at 20 cm from the root, tips 1 cm below the root", "crest +20 mm at 200 mm, tip -10 mm"),
        ("crest 3 % high 20 % in from the tip, tips at the height of the root", "crest +3 % at 20 % from the tip, tip 0"),
        ("gull wing, highest point 4 % above the root halfway out, tip 1 % above the root", "crest +4 % at 50 %, tip +1 %"),
        ("surf, 90 kg rider, 10 to 20 kn, area 800 cm2, span under 900 mm, tip chord 5 % of the root chord. Gull with crest 3 % at 40 %, tips -4 %, 3 % camber, 12 % thick at 30 %.", "crest +3 % at 40 %, tip -4 %"),
        ("gull with a crest of 3 % of the whole span at 40 %, tips at the height of the root", "crest +6 % at 40 %, tip 0"),
        ("gull with a crest of 3 % at 40 % of the span, tips at the height of the root", "crest +3 % at 40 %, tip 0"),
        ("not a flat wing but a gull with its crest 3 % high at 40 %, tip 0", "crest +3 % at 40 %, tip 0"),
        ("gull crest 3 % at 40 %, tip -4 %\n\nAdditional designer goal/criterion override:\ncrest 2 % at 50 %, tip 0", "crest +2 % at 50 %, tip 0"),
        ("gull with crest +5% at 35% half span, tip -6%", "crest +5 % at 35 %, tip -6 %"),
        ("polyhedral wing: up 3 % at 30 %, flat to 70 %, then down to -4 % at the tip", "+3 % at 30 %, +3 % at 70 %, tip -4 %, straight"),
        ("a gull 3% at 40% and -4% at the tip", "crest +3 % at 40 %, tip -4 %"),
        ("50% +2%, 75% -1%, tip 0", "no"),
        ("3%@40%, -1%@75%, tip 0, a gull", "+3 % at 40 %, -1 % at 75 %, tip 0"),
        ("Gull wing\ncrest 3 % at 40 %\ntip -4 %", "crest +3 % at 40 %, tip -4 %"),
        ("Gull wing. Crest: 3% at 40%. Tip: -4%. Root chord 120 mm.", "crest +3 % at 40 %, tip -4 %"),
        ("a gull with a 4 % crest at one third of the half span, tip 0", "crest +4 % at 33.33 %, tip 0"),
        ("Gull wing: the crest is 15 mm above the root, 180 mm out from the root. The tips are level with the root.", "crest +15 mm at 180 mm, tip 0"),
        ("Gull wing: crest 3 % at 40 %. Tips level.", "crest +3 % at 40 %, tip 0"),
        ("Gull wing, crest 3 % at 40 %, level tips", "crest +3 % at 40 %, tip 0"),
        ("Gull wing: crest 3 % at 40 %. Level tips.", "crest +3 % at 40 %, tip 0"),
        ("Gull wing: crest 3 % at 40 %. The tip is as high as the root.", "crest +3 % at 40 %, tip 0"),
        ("Gull wing: crest 3 % at 40 %. Tips at root height.", "crest +3 % at 40 %, tip 0"),
        ("Gull wing with a crest of 3 % at 40 % and tips at root level", "crest +3 % at 40 %, tip 0"),
        ("Gull wing: crest 3 % at 40 %. The tips are at the same height as the root.", "crest +3 % at 40 %, tip 0"),
        ("Gull wing: crest 3 % at 40 %. The tips come back to the height of the root.", "crest +3 % at 40 %, tip 0"),
        ("a gull wing with the tips level with the root", "crest +5 % at 30 %, tip 0"),
        ("gull, crest 3 % at mid-span, tips 2 % down", "crest +3 % at 50 %, tip -2 %"),
        ("gull with its crest at 40 % and 3 % high, tips drooping by 4 %", "crest +3 % at 40 %, tip -4 %"),
        ("the wing rises to a 3 % crest at 40 %, then drops to -2 % at the tip", "crest +3 % at 40 %, tip -2 %"),
        ("heights: 50% +2%, 75% -1%, tip 0", "+2 % at 50 %, -1 % at 75 %, tip 0"),
        ("Gull wing. Root 0, crest 18 mm high 150 mm out, trough 9 mm below the root 300 mm out, tip 5 mm above the root.", "crest +18 mm at 150 mm, trough -9 mm at 300 mm, tip +5 mm"),
        // No heights, or none of this wing.
        ("a 900 mm gull wing", "no"),
        ("a gull wing. Tip 30 mm wide, root 12 % thick", "no"),
        ("a gull wing, 20 % more glide at 12 kn, half the drag, 90 % of my riding at 15 kn", "no"),
        ("Height along the span of the thickness:\n- root: 12 %\n- 50 %: 10 %", "no"),
        ("a gull wing 900 mm", "no"),
        ("3 % camber on a gull", "no"),
        ("a gull wing", "no"),
        ("On the gull go with 5%.", "no"),
        ("a gull wing with a crest of 5 % of the half span", "no"),
        ("no gull with a 3 % crest at 40 %", "no"),
        ("the shop says \"a gull with crest 3 % at 40 %\"", "no"),
        ("my old wing has a crest of 3 % at 40 %", "no"),
        ("camber 2 % at 40 %, 3 % at 80 %", "no"),
        ("gull wing, tip chord 30 mm, sweep 20 mm at the tip, 12 % thick at the root", "no"),
        ("for waves with crests of 900 mm, high aspect, 20 % more glide at 12 kn", "no"),
        ("rounded tips of 10 mm, corners rounded by 5 mm", "no"),
        // Named in a sentence, and no wing.
        ("Gull wing: crest 3 % at 40 %. Flat tips.", "?\"Flat tips\" can mean"),
        ("gull: +2 % at 50 %, +3 % at 50 %, tip 0", "?Two heights stand at one place"),
        ("gull crest 3 % at 140 %, tip 0", "?not between the root (0 %) and the tip (100 %)"),
        ("gull: +20 % at 50 %, -20 % at 60 %, tip 0", "?Workbench draws at most 45"),
        ("gull crest 2 % at 40 %, +3 % at 50 %, tip 0", "?You call 40 % a crest of +2 %"),
        ("gull crest 3 % at 40 %, trough at 75 %, tip 0", "?no height for the trough at 75 %"),
        ("gull with a crest of 3 to 5 % at 40 %", "?is a range"),
        ("gull crest 3 % at 40 %, the tip drops to 4 %", "?Write + or - before the number"),
        ("gull crest 3 % at 40 %, tip 4 %", "?can be above or below the root"),
        ("gull crest 5 % at 40 %, tips 8 % below the crest", "?against the root"),
        ("gull: root 2 %, crest 3 % at 40 %", "?the root itself is 0"),
        ("gull: smooth, straight panels, +2 % at 50 %, tip 0", "?State one of them"),
        ("polyhedral: +1 % at 10 %, +2 % at 30 %, +3 % at 50 %, +2 % at 70 %, 0 at 90 %, tip 0", "?at most 4 corners"),
        // A sign with a blank behind it, a typographic one, and one in words.
        ("Gull, \u2212 2% at 50%, tip 0", "-2 % at 50 %, tip 0"),
        ("Gull, \u22122 % at 50 %, tip 0", "-2 % at 50 %, tip 0"),
        ("Gull, crest +2 % at 30 %, - 2 % at 60 %, tip 0", "crest +2 % at 30 %, -2 % at 60 %, tip 0"),
        ("Gull, crest 2 % at 30 %, minus 2 % at 60 %, tip plus 1 %", "crest +2 % at 30 %, -2 % at 60 %, tip +1 %"),
        ("Gull with crest +2 % at 30 %, tips \u2011 3 %", "crest +2 % at 30 %, tip -3 %"),
        ("Gull - 2 % at 50 %, tip 0", "?can be a minus or a dash"),
        ("Gull:\n- 2 % at 50 %\n- tip 0", "?can be a minus or a dash"),
        ("Gull, crest +3 % at 40 % +/- 1 %, tip 0", "crest +3 % at 40 %, tip 0"),
        // A sign against its words.
        ("Gull, crest 2 % at 40 %, tip +3% below root", "?says two things"),
        ("Gull, crest 2 % at 40 %, tip -3% above the root", "?says two things"),
        ("Gull, crest 2 % at 40 %, tips droop by +3 %", "?says two things"),
        ("Gull, crest 2 % at 40 %, tip -3% below the root", "crest +2 % at 40 %, tip -3 %"),
        // A refused curve.
        ("Gull, no straight panels, crest +2% at 40%, tip 0", "crest +2 % at 40 %, tip 0"),
        ("Gull, crest +2% at 40% without straight panels, tip 0", "crest +2 % at 40 %, tip 0"),
        ("Gull, smooth, no kinks, sharp corners or facets, crest +2% at 40%, tip 0", "crest +2 % at 40 %, tip 0"),
        ("a smooth gull, not polyhedral, +2 % at 40 %, tip 0", "+2 % at 40 %, tip 0"),
        ("gull, not smooth but straight panels: crest +2 % at 40 %, tip 0", "crest +2 % at 40 %, tip 0, straight"),
        ("gull, not smooth, crest +2 % at 40 %, tip 0", "?do not want a smooth curve"),
        // A percent of something else.
        ("Gull, +2% flex at 50%, tip 0", "crest +5 % at 30 %, tip 0"),
        ("Gull, crest 3 % at 40 %, +2 % wobble at 70 %, tip 0", "crest +3 % at 40 %, tip 0"),
        ("Gull, crest 3 % at 40 %, twist 0 at the root, tip -2 %", "?does not understand \"tip -2 %\""),
        ("gull, crest 3% at 40%; 12% thick; tip -4%", "crest +3 % at 40 %, tip -4 %"),
        ("gull, crest 3% at 40%, washout 2%, tip -4%", "?does not understand \"tip -4%\""),
        ("gull wing; twist: root 0, tip -2 %", "no"),
        ("gull wing, 30 cm under the surface at 12 kn, 10% stronger than my old one", "no"),
        ("gull wing, crest 3 % at 40 %, tip somewhere around -4 %", "crest +3 % at 40 %, tip -4 %"),
        ("gull wing, no crest, tip -4%", "?and a gull has one"),
        ("a wing with 3% dihedral at 60%", "?You gave no height for the tip"),
        ("a wing with 3% dihedral at 60%, tip 7 % above the root", "+3 % at 60 %, tip +7 %"),
        ("gull wing, tips down 5 degrees", "?does not understand"),
        // A number that is not understood is asked for, and no default stands in its place.
        ("Gull wing. Crest about 3-ish % at 40 %, tip 0", "?does not understand"),
        ("gull, crest 1 inch at 40%, tip 0", "?does not understand \"crest 1 inch at 40%\""),
        ("gull, crest 30 at 180, tip -15", "?does not understand \"crest 30 at 180\""),
        ("gull, crest 0.03 at 0.4", "?does not understand"),
        ("gull wing but not too strong: 2% at 40%, tip -2%", "?does not understand"),
        ("gull, left wing 3% at 40%, right wing 2% at 40%, tip 0", "?does not understand"),
        ("gull, maybe 3% or 4% at 40%, tip 0", "?does not understand"),
        ("gull mit 3 % bei 40 %, tip 0", "?does not understand"),
        ("gull, crest 3% at 40%, tip angle -5 degrees", "?does not understand"),
        ("gull, crest 3% of chord at 40%, tip 0", "?is stated of the chord"),
        ("an inverted gull", "?An inverted gull has its trough inside"),
        ("inverted gull: -3% at 40%, tip +4%", "-3 % at 40 %, tip +4 %"),
        ("gull, rise to 3% at 40% then flat to the tip", "+3 % at 40 %, tip +3 %"),
        ("gull, rise to 3% at 40%, stay there until 70%, tip -2%", "+3 % at 40 %, +3 % at 70 %, tip -2 %"),
        ("flat to 30%, then up 4% at 60%, tip 0, gull", "0 at 30 %, +4 % at 60 %, tip 0"),
        ("gull: root=0; 0.4=+3%; 0.75=-1%; tip=0", "+3 % at 40 %, -1 % at 75 %, tip 0"),
        ("gull\n| place | height |\n| 40% | +3% |\n| tip | -4% |", "+3 % at 40 %, tip -4 %"),
        ("gull, 3% high at 40% out from the root and 4% low at the tip", "+3 % at 40 %, tip -4 %"),
        ("Gull, crest 3 % at 40 %, +2 % bounce at 70 %, tip 0", "crest +3 % at 40 %, tip 0"),
        ("Gull, crest 3 % at 40 %, stiffer by 2 %, tip 0", "crest +3 % at 40 %, tip 0"),
        ("Gull, crest +3 % at 40 %, camber +2 % at 35 %, twist -2 % at 90 %, tip 0", "crest +3 % at 40 %, tip 0"),
        ("gull crest 3 % at 40 % twist 2 % at 80 % tip 0", "crest +3 % at 40 %, tip 0"),
        ("gull, crest +3 % at 40 %, tip chord 8 % of the root chord, tip thickness 9 %, tip twist -2 %, tip 0", "crest +3 % at 40 %, tip 0"),
        ("a gull wing with flat tips", "no"),
        ("a gull wing, the tips are flat", "no"),
        ("Compare a 2 % gull and a 4 % gull", "?two gulls, +2 % and +4 %"),
        // As people type.
        ("gull wng crest +3% @ 40, tips -4", "crest +3 % at 40 %, tip -4 %"),
        ("gull 3% up at 40% n tips 4% down", "crest +3 % at 40 %, tip -4 %"),
        ("make it a gull: peak 12mm at 150mm from root, tips 10mm lower than root", "crest +12 mm at 150 mm, tip -10 mm"),
        ("gull, crest 15 mm high 100 mm from the tip, tip level with root", "crest +15 mm at 100 mm from the tip, tip 0"),
        ("crest 3% at 40% of the half-span; tips: -2%", "crest +3 % at 40 %, tip -2 %"),
        ("Gull wing - crest 4 % at 35 %, tips - 3 %", "crest +4 % at 35 %, tip -3 %"),
        ("gull, high point 4% @ 1/3 span, tips 2% under root", "crest +4 % at 33.33 %, tip -2 %"),
        ("up 2% at half span, down 1% at three quarters, tip 0, gull", "+2 % at 50 %, -1 % at 75 %, tip 0"),
        ("I want a gull with the crest about 30mm high roughly 200mm out and tips that end 20mm below the root", "crest +30 mm at 200 mm, tip -20 mm"),
        ("gull heights\n50% 2%\n75% -1%\ntip 0", "?Write the height first"),
        ("gull: 25% +1.5%, 50% +3%, 75% +1%, 100% -2%", "+1.5 % at 25 %, +3 % at 50 %, +1 % at 75 %, tip -2 %"),
        ("gull, crest at 40 % = 3 %, tip = -4 %", "crest +3 % at 40 %, tip -4 %"),
        ("gull: crest 3,5 % at 42,5 %, tip -1,5 %", "crest +3.5 % at 42.5 %, tip -1.5 %"),
        ("gull: crest +3%, 40% out; tip -2%", "crest +3 % at 40 %, tip -2 %"),
        ("gull with 2 % crest at 30% span", "crest +2 % at 30 %, tip -3.2 %"),
        ("gull crest 3 percent at 40 percent tip minus 2 percent", "crest +3 % at 40 %, tip -2 %"),
        ("seagull wing, tips 3 % lower than the root, top of the arch 4% at 35%", "+4 % at 35 %, tip -3 %"),
        ("gull with a dip of 1 % at 75 %, crest 2 % at 50 %, tip 0", "trough -1 % at 75 %, crest +2 % at 50 %, tip 0"),
        ("polyhedral with 2 panels: +3% at 50%, tip +1%", "+3 % at 50 %, tip +1 %, straight"),
        ("gull: crest 3% at 40% (18 mm), tip 0", "crest +3 % at 40 %, tip 0"),
        ("gull, crest 20mm, tip -10mm", "crest +20 mm at 30 %, tip -10 mm"),
        ("gull wing, 3% dihedral at 40%, 2% anhedral at the tip", "+3 % at 40 %, tip -2 %"),
        ("gull; crest 3 % at 40 % from the root, trough 1 % at 20 % from the tip, tip 0", "crest +3 % at 40 %, trough -1 % at 20 % from the tip, tip 0"),
        ("gull. At 30 % the wing is 2 % above the root, at 60 % it is 1 % below, tip 0.", "+2 % at 30 %, -1 % at 60 %, tip 0"),
        ("gull: root 0 mm, 150 mm +12 mm, 300 mm -5 mm, tip 0 mm", "+12 mm at 150 mm, -5 mm at 300 mm, tip 0"),
        ("gull +3%/40%, -1%/75%, tip 0", "+3 % at 40 %, -1 % at 75 %, tip 0"),
        ("gull crest at 10 % at 50 %, tip 0", "?stand side by side"),
        ("gull: crest 3 % higher than the tips at 40 %", "?against the root"),
        ("a gull with the crest 2 % of the full span up at 40 %, tips 1 % of full span down", "crest +4 % at 40 %, tip -2 %"),
        ("gull crest +0.1 % at 40 %, tip 0", "?only 0.1 % out of"),
    ];

    /// <summary>The numbers of an expectation, read from its own text and by nothing of the product: where, and how high, in percent of a half span of 450 mm.</summary>
    private static (double Eta, double Height)[] NumbersOf(string expected)
    {
        static double Percent(string number, string unit) => double.Parse(number, System.Globalization.CultureInfo.InvariantCulture) / (unit == "mm" ? 4.5 : 1);
        return [.. expected.Split(", ").Where(p => p != "straight").Select(p =>
        {
            var m = System.Text.RegularExpressions.Regex.Match(p, @"^(?:tip (?<tip>\S+)(?: (?<tu>%|mm))?|(?:crest |trough )?(?<h>\S+)(?: (?<hu>%|mm))? at (?<p>\S+) (?<pu>%|mm)(?<from> from the tip)?)$");
            Assert.True(m.Success, p);
            if (m.Groups["tip"].Success) return (100, Percent(m.Groups["tip"].Value, m.Groups["tu"].Value));
            double at = Percent(m.Groups["p"].Value, m.Groups["pu"].Value);
            return (m.Groups["from"].Success ? 100 - at : at, Percent(m.Groups["h"].Value, m.Groups["hu"].Value));
        })];
    }

    private static string Compact(WingHeightRequest? read) => read is null ? "no" : read.Problem is { } problem ? "?" + problem
        : string.Join(", ", read.Points.Select(p => p.Words)) + (read.Straight ? ", straight" : "");

    private static MultiSectionWingSpec Spec(WingHeightRequest? heights, PlanformOutline outline = PlanformOutline.Tapered) => new("Heights", 0.9, 0.12, 0.05, outline, ArchFamily.Flat, 0, 0, -1,
        [new("root", 0.0, "cfdw-glide-root-115", 0.115), new("tip", 1.0, "cfdw-tip-ramp-084", 0.084)]) { Heights = heights };

    /// <summary>The height of the leading edge over the root in percent of the half span, read from the placed sections and not from the curve.</summary>
    private static double Height(byte[] source, double eta) => 100 * Placement.Sections(source, [eta], [0, 1], CancellationToken.None)[0].Frame.ElevationMeters / 0.45;

    [Fact]
    public void EachSentence_IsReadAsItSays_AndItsWingHasTheStatedHeights()
    {
        var wrong = new List<string>();
        foreach (var (words, expected) in Sentences)
        {
            var read = WingHeightRequest.In(words);
            string got = Compact(read), line = words.ReplaceLineEndings(" / ");
            string measured = "";
            if (expected[0] == '?' ? !got.StartsWith('?') || !got.Contains(expected[1..], StringComparison.Ordinal) : got != expected) wrong.Add($"\"{line}\": {got}, not {expected}");
            else if (read is { Problem: null })
            {
                byte[] source = MultiSectionRecipeSeeder.EmitFoilDsl(Spec(read)).FoilDslBytes;
                var check = WingHeightCheck.Of(read, source);
                measured = check.Words;
                // The expectation is the text of the table: a place that is dropped on the way is missed here.
                var stated = NumbersOf(expected);
                if (!check.Met || check.Points.Count != stated.Length) wrong.Add($"\"{line}\": {check.Points.Count} of {stated.Length}: {check.Words}");
                foreach (var (at, high) in stated)
                    if (Math.Abs(Height(source, at / 100) - high) > 1e-3) wrong.Add($"\"{line}\": {Height(source, at / 100)} % at {at} %, not {high}");
            }
            TestContext.Current.TestOutputHelper?.WriteLine($"{line} | {got} | {measured}");
        }
        Assert.True(wrong.Count == 0, string.Join("\n", wrong));
    }

    /// <summary>Words about a tip, a crest or a trough that are not understood are named, with heights and without, and no default hides them.</summary>
    [Fact]
    public void WordsThatAreNotUnderstood_AreNamed()
    {
        foreach (var (words, named) in new[]
        {
            ("Gull wing: crest 3 % at 40 %. The tips come back up to where the middle is.", "The tips come back up to where the middle is"),
            ("Gull wing: crest 3 % at 40 %, tips a bit lower", "tips a bit lower"),
            ("Gull wing with tips 4 % below the root. The crest sits rather far out.", "The crest sits rather far out"),
            ("A gull wing. The tips hang a little.", "The tips hang a little"),
            ("A gull wing, crest 3 % at 40 %, no drooped tips", "no drooped tips"),
            ("A gull wing. The tips are level with the crest.", "The tips are level with the crest"),
            ("A gull wing. Flat tips.", "Flat tips"),
            ("Gull, crest 3 % at 40 %, +2 % wobble at 70 %, tip 0", "+2 % wobble at 70 %"),
            ("Gull, crest 3 % at 40 %, nicer by 2 %, tip 0", "nicer by 2 %"),
            ("Gull, crest 3 % at 40 % (18 mm), tip 0", "18 mm"),
            ("Gull: crest 3 % at 40 %. I do not want the tips below the root.", "I do not want the tips below the root"),
        })
        {
            string said = WingHeightRequest.ReadingOf(words) ?? "";
            Assert.Contains($"Not read as a height: \"{named}", said, StringComparison.Ordinal);
            Assert.DoesNotContain("You gave no height for the tip", said, StringComparison.Ordinal);
        }
        Assert.Contains("No height was read for the tip, so it stands 4.8 % below the root", WingHeightRequest.ReadingOf("Gull wing: crest 3 % at 40 %, tips a bit lower"), StringComparison.Ordinal);
        // A percent with a name of its own is left to the reader of sizes, and that one names it.
        foreach (string other in new[] { "flex", "bounce" })
            Assert.Contains(WingRequestReader.Read($"Gull, +2 % {other} at 50 %, tip 0").Readings, r => r.Unused is not null && r.Words.Contains("2 %", StringComparison.Ordinal));
        foreach (string words in new[] { "a gull wing with drooped tips", "gull wing. Tip must be rounded, tip chord 30 mm.", "a gull wing spanwise bend to minimize effects of ventilation during tip breaches", "a gull wing with a crest", "rounded tips, tips a bit lower" })
            Assert.Null(WingHeightRequest.ReadingOf(words));
        Assert.DoesNotContain("Not read", WingHeightRequest.ReadingOf(LongForm), StringComparison.Ordinal);
    }

    [Fact]
    public void TheExampleOfTheProposal_IsItsCurve_SmoothAndWithCorners()
    {
        double Mm(double v) => Math.Round(1000 * v, 9);
        var (knots, x, height) = WingHeightRequest.In("gull: +2 % at 50 %, -1 % at 75 %, tip 0")!.Channel(0.45);
        Assert.Equal([0, 0, 0, 0, 0.5, 0.5, 0.75, 0.75, 1, 1, 1, 1], knots);
        Assert.Equal([0, 0, 9, 9, -4.5, -4.5, -2.25, 0], height.Select(Mm));
        Assert.Equal(0.583333333, x[3], 9);
        (knots, _, height) = WingHeightRequest.In("polyhedral: +2 % at 50 %, -1 % at 75 %, tip 0")!.Channel(0.45);
        Assert.Equal([0, 0, 0, 0, 0.5, 0.5, 0.5, 0.75, 0.75, 0.75, 1, 1, 1, 1], knots);
        Assert.Equal([0, 3, 6, 9, 4.5, 0, -4.5, -3, -1.5, 0], height.Select(Mm));
    }

    /// <summary>Between two places the curve stays between their heights, whatever the numbers.</summary>
    [Fact]
    public void ASmoothCurve_HasNoBumpOfItsOwn()
    {
        foreach (string words in new[] { "gull: +1 % at 10 %, +2 % at 15 %, +6 % at 60 %, -1 % at 80 %, tip 0", "gull: +1 % at 30 %, +1 % at 50 %, +4 % at 70 %, tip 3.9 % above the root", "gull: -2 % at 20 %, +3 % at 50 %, -4 % at 70 %, +1 % at 85 %, tip -1 %" })
        {
            var read = WingHeightRequest.In(words)!;
            Assert.Null(read.Problem);
            var all = read.At(0.45);
            byte[] source = MultiSectionRecipeSeeder.EmitFoilDsl(Spec(read, PlanformOutline.ShearedEllipse)).FoilDslBytes;
            var curve = FoilSource.Parse(source).Definition!.Curves["dihedral"];
            for (int i = 1; i < all.Count; i++)
                for (int k = 0; k <= 50; k++)
                {
                    double share = WingEstimates.OrdinateAt(curve, all[i - 1].Eta + (all[i].Eta - all[i - 1].Eta) * k / 50) / 0.45;
                    Assert.InRange(share, Math.Min(all[i - 1].Share, all[i].Share) - 1e-9, Math.Max(all[i - 1].Share, all[i].Share) + 1e-9);
                }
        }
    }

    /// <summary>A planted wrong wing: the crest is too low and too far inboard, there is a bump that nobody asked for, or no crest at all.</summary>
    [Fact]
    public void AWrongWing_IsNamedAsAMiss_WithBothNumbers()
    {
        string Said(string asked, string built) => WingHeightCheck.Line(asked, MultiSectionRecipeSeeder.EmitFoilDsl(Spec(built == "" ? null : WingHeightRequest.In(built))).FoilDslBytes)!;
        const string asked = "gull: +2 % at 50 %, -1 % at 75 %, tip 0";
        Assert.StartsWith("Your heights are missed: asked +2.0 % (+9.0 mm) at 50 % (225 mm), got +1.4 % (+6.3 mm) at 46 % (207 mm): missed; asked -1.0 % (-4.5 mm) at 75 % (338 mm), got -1.0 % (-4.5 mm) at 75 % (338 mm); asked 0.0 % (0.0 mm) at the tip, got 0.0 % (0.0 mm).", Said(asked, "gull: +1.4 % at 46 %, -1 % at 75 %, tip 0"), StringComparison.Ordinal);
        Assert.Contains("It also turns at 10 % (+1.0 %, +4.5 mm) and 20 % (-1.0 %, -4.5 mm), which you did not ask for.", Said(asked, "gull: +1 % at 10 %, -1 % at 20 %, +2 % at 50 %, -1 % at 75 %, tip 0"), StringComparison.Ordinal);
        Assert.Contains("asked +2.0 % (+9.0 mm) at 50 % (225 mm), got 0.0 % (0.0 mm) at 50 % (225 mm), and it has no crest: missed", Said(asked, ""), StringComparison.Ordinal);
        Assert.Contains("asked -2.0 % (-9.0 mm) at the tip, got -1.5 % (-6.8 mm): missed", Said("crest 2 % at 50 %, tip -2 %", "crest 2 % at 50 %, tip -1.5 %"), StringComparison.Ordinal);
        Assert.StartsWith("Your heights are met: asked +4.44 % (+20.0 mm) at 40 % (180 mm), got +4.44 % (+20.0 mm) at 40 % (180 mm)", Said("crest +20 mm at 180 mm, tip 0", "crest +20 mm at 180 mm, tip 0"), StringComparison.Ordinal);
        Assert.Equal("Your heights cannot stand on this wing. The place 600 mm is not on this wing: one half is 450 mm long. State a place between the root and the tip.", Said("crest 20 mm at 600 mm from the root, tip 0", ""));
        Assert.Null(WingHeightCheck.Line("a gull wing", []));
    }

    /// <summary>The command sets exactly this curve on the open wing and keeps the rest; a second one, a polyhedral one and an undo work on it.</summary>
    [Fact]
    public void TheEditCommand_SetsTheHeights_AndKeepsTheRest()
    {
        var spec = Spec(null, PlanformOutline.ShearedEllipse) with { CornerLeMeters = 0.002, CornerTeMeters = 0.002,
            Stations = [new("root", 0.0, "cfdw-glide-root-115", 0.115), new("55%", 0.55, "cfdw-surf-105", 0.105), new("tip", 1.0, "cfdw-tip-ramp-084", 0.084)] };
        byte[] source = MultiSectionRecipeSeeder.EmitFoilDsl(spec).FoilDslBytes;
        using var session = new AuthoringSession();
        session.Open(source, Guid.NewGuid().ToString("D"), true);
        var done = new List<byte[]> { source };
        StudioCommandOutcome Do(string command)
        {
            var parsed = StudioSlashCommandParser.Parse(command);
            Assert.True(parsed.IsValid, parsed.ErrorMessage);
            return StudioEditExecutor.ExecuteEdit(session, (StudioSlashCommand.Edit)parsed.Command!);
        }
        foreach (string heights in new[] { "50% +2%, 75% -1%, tip 0", "straight panels, 50% +2%, 75% -1%, tip 0, free the root", "crest 20 mm at 180 mm, tip 4 % below the root" })
        {
            var said = Do("/edit height " + heights);
            Assert.True(said.Succeeded, said.ReceiptLine);
            Assert.Contains("Your heights are met:", said.ReceiptLine, StringComparison.Ordinal);
            byte[] now = session.Snapshot().Source;
            Assert.Equal(MultiSectionRecipeSeeder.EmitFoilDsl(spec with { Heights = WingHeightRequest.In("heights: " + heights) }).SurfaceHash, FoilSource.Parse(now).SurfaceHash);
            done.Add(now);
        }
        // Each undo goes one edit back, to the bytes that stood there.
        for (int i = done.Count - 2; i >= 0; i--) { session.Undo(Guid.NewGuid().ToString("D")); Assert.Equal(done[i], session.Snapshot().Source); }
        Assert.Equal(StudioSlashCommandParser.SyntaxErrorCode, StudioSlashCommandParser.Parse("/edit height").ErrorCode);
        Assert.Contains("no height for the trough", StudioSlashCommandParser.Parse("/edit height crest 2% at 40%, trough at 70%").ErrorMessage);
        byte[] before = session.Snapshot().Source;
        var refused = Do("/edit height crest 20 mm at 700 mm from the root, tip 0");
        Assert.True(!refused.Succeeded && refused.ReceiptLine.Contains("is not on this wing", StringComparison.Ordinal), refused.ReceiptLine);
        Assert.Equal(before, session.Snapshot().Source);
    }

    /// <summary>The same wing as text with locks of the person's own, or of an older version of the language.</summary>
    private static string Text(string locks, string version)
    {
        string text = System.Text.Encoding.UTF8.GetString(MultiSectionRecipeSeeder.EmitFoilDsl(Spec(null)).FoilDslBytes);
        text = System.Text.RegularExpressions.Regex.Replace(text, "^foildsl \"[^\"]+\"", $"foildsl \"{version}\"");
        return locks.Length == 0 ? text : text[..text.LastIndexOf('}')] + "  " + locks + "\n}\n";
    }

    private static (StudioCommandOutcome Said, string Now) Edit(string source, string command)
    {
        using var session = new AuthoringSession();
        session.Open(System.Text.Encoding.UTF8.GetBytes(source), Guid.NewGuid().ToString("D"), true);
        var parsed = StudioSlashCommandParser.Parse(command);
        Assert.True(parsed.IsValid, parsed.ErrorMessage);
        var said = StudioEditExecutor.ExecuteEdit(session, (StudioSlashCommand.Edit)parsed.Command!);
        return (said, System.Text.Encoding.UTF8.GetString(session.Snapshot().Source));
    }

    private static string[] LocksOf(string source) => [.. FoilSource.Parse(System.Text.Encoding.UTF8.GetBytes(source)).Definition!.Locks.Select(l => $"{l.Kind} {l.Channel.Text}")];

    /// <summary>The locks of the person stay as they are. Where the heights need one to go, the command says which, changes nothing, and waits for the word.</summary>
    [Fact]
    public void TheEditCommand_LeavesTheLocksOfThePerson()
    {
        const string panels = "/edit height straight panels, 50% +2%, 75% -1%, tip 0", smooth = "/edit height 50% +2%, 75% -1%, tip 0";
        string five = Text("", "4.3");
        var (asks, now) = Edit(five, panels);
        Assert.True(!asks.Succeeded && asks.ReceiptLine.Contains("add: free the root", StringComparison.Ordinal) && now == five, asks.ReceiptLine);
        var (freed, free) = Edit(five, panels + ", free the root");
        Assert.True(freed.Succeeded && freed.ReceiptLine.Contains("The lock root_mirror dihedral is gone", StringComparison.Ordinal), freed.ReceiptLine);
        Assert.Equal(["root_mirror leading", "root_mirror trailing", "root_mirror twist", "root_mirror thickness"], LocksOf(free));
        // A wing without locks keeps none, and one with a single lock keeps that one.
        Assert.Empty(LocksOf(Text("locks { }", "4.3")));
        foreach (string command in new[] { smooth, panels })
        {
            var (said, bare) = Edit(Text("locks { }", "4.3"), command);
            Assert.True(said.Succeeded, said.ReceiptLine);
            Assert.Empty(LocksOf(bare));
            (said, bare) = Edit(Text("locks { root_mirror twist }", "4.3"), command);
            Assert.True(said.Succeeded, said.ReceiptLine);
            Assert.Equal(["root_mirror twist"], LocksOf(bare));
        }
        // The last lock that goes leaves none behind.
        Assert.Empty(LocksOf(Edit(Text("locks { root_mirror dihedral }", "4.3"), panels + ", free the root").Now));
    }

    /// <summary>A file of FoilDSL 4.0 holds 6 to 10 points in a curve. More or fewer make it a file of 4.1, and the receipt says so.</summary>
    [Fact]
    public void TheEditCommand_WorksOnAnOlderFile()
    {
        foreach (var (heights, version) in new[] { ("50% +2%, 75% -1%, tip 0", "4.0"), ("tip -4%", "4.1"), ("20% +2%, 40% -1%, 60% +2%, 80% -1%, tip 0", "4.1") })
        {
            var (said, now) = Edit(Text("", "4.0"), "/edit height " + heights);
            Assert.True(said.Succeeded && now.StartsWith($"foildsl \"{version}\"", StringComparison.Ordinal), heights + ": " + said.ReceiptLine);
            Assert.Equal(version == "4.1", said.ReceiptLine.Contains("The file is now FoilDSL 4.1", StringComparison.Ordinal));
        }
    }

    /// <summary>
    /// A station between root and tip is printed as a share. So an edit of a curve changes the text, and the hash, of a saved file that holds it as a
    /// length, and not the station itself. Open and undo keep the bytes of that file.
    /// </summary>
    [Fact]
    public void AStationAsALength_IsPrintedAsAShareByAnEdit_AndStaysAsSavedByOpenAndUndo()
    {
        var spec = Spec(null) with { Stations = [new("root", 0.0, "cfdw-glide-root-115", 0.115), new("50%", 0.5, "cfdw-surf-105", 0.105), new("tip", 1.0, "cfdw-tip-ramp-084", 0.084)] };
        string printed = System.Text.Encoding.UTF8.GetString(MultiSectionRecipeSeeder.EmitFoilDsl(spec).FoilDslBytes);
        string text = System.Text.RegularExpressions.Regex.Replace(printed, @"at 50(?:\.0+)?\s*% profile", "at 225 mm profile");
        Assert.NotEqual(printed, text);
        byte[] saved = System.Text.Encoding.UTF8.GetBytes(text);
        using var session = new AuthoringSession();
        session.Open(saved, Guid.NewGuid().ToString("D"), true);
        Assert.Equal(saved, session.Snapshot().Source);
        var said = StudioEditExecutor.ExecuteEdit(session, (StudioSlashCommand.Edit)StudioSlashCommandParser.Parse("/edit height 50% +2%, tip 0").Command!);
        Assert.True(said.Succeeded, said.ReceiptLine);
        string edited = System.Text.Encoding.UTF8.GetString(session.Snapshot().Source);
        Assert.Contains(" at 50% profile", edited, StringComparison.Ordinal);
        Assert.DoesNotContain("225 mm profile", edited, StringComparison.Ordinal);
        Assert.Equal(0.5, FoilSource.Parse(session.Snapshot().Source).Definition!.Assignments[1].Eta);
        session.Undo(Guid.NewGuid().ToString("D"));
        Assert.Equal(saved, session.Snapshot().Source);
    }

    private static byte[] Built(string heights) => MultiSectionRecipeSeeder.EmitFoilDsl(Spec(WingHeightRequest.In(heights))).FoilDslBytes;

    /// <summary>Two places that stand close together each keep their own requirement, and a correct wing meets both.</summary>
    [Fact]
    public void CloseNeighbours_EachKeepTheirRequirement()
    {
        var asked = WingHeightRequest.In("gull: +2 % at 50 %, +2 % at 50.4 %, tip 0")!;
        Assert.Equal(3, WingHeightCheck.Of(asked, Built("gull: +2 % at 50 %, tip 0")).Points.Count);
        asked = WingHeightRequest.In("gull: +2 % at 50 %, +2.15 % at 51.5 %, tip 0")!;
        var check = WingHeightCheck.Of(asked, Built("gull: +2 % at 50 %, +2.15 % at 51.5 %, tip 0"));
        Assert.True(check.Met && check.Points.Count == 3, check.Words);
        check = WingHeightCheck.Of(WingHeightRequest.In("gull: +2 % at 50 %, +2.5 % at 51.5 %, tip 0")!, Built("gull: +2 % at 50 %, tip 0"));
        Assert.True(!check.Met && !check.Points[1].Met, check.Words);
    }

    /// <summary>A smooth wing at all the right heights is not the straight panels that were asked for, and the other way round.</summary>
    [Fact]
    public void ASmoothWing_IsNoStraightPanels_AndACornerIsNoSmoothCurve()
    {
        foreach (string heights in new[] { "crest 0.5 % at 50 %, tip 0", "crest 2 % at 50 %, trough -1 % at 75 %, tip 0", "+1 % at 25 %, +2 % at 50 %, +3 % at 75 %, tip +4 %", "tip -5 %", "+0.3 % at 40 %, tip +8 %" })
        {
            string smooth = "heights: smooth, " + heights, straight = "heights: straight panels, " + heights;
            Assert.StartsWith("Your heights are met:", WingHeightCheck.Line(smooth, Built(smooth)), StringComparison.Ordinal);
            Assert.StartsWith("Your heights are met:", WingHeightCheck.Line(straight, Built(straight)), StringComparison.Ordinal);
            string line = WingHeightCheck.Line(straight, Built(smooth))!;
            Assert.True(line.StartsWith("Your heights are missed:", StringComparison.Ordinal) && line.Contains("It is no straight panel", StringComparison.Ordinal), heights + ": " + line);
            if (heights.Contains(" at ", StringComparison.Ordinal) && !heights.StartsWith("+1 %", StringComparison.Ordinal) && !heights.StartsWith("+0.3", StringComparison.Ordinal))
                Assert.Contains("It has a corner at 50 %", WingHeightCheck.Line(smooth, Built(straight)), StringComparison.Ordinal);
        }
    }

    /// <summary>The steepest place of a smooth curve stands between two samples of any grid: the limit is that of the curve itself.</summary>
    [Fact]
    public void TheSteepestSlope_IsThatOfTheCurve()
    {
        Assert.Contains("45.1 degrees", WingHeightRequest.In("heights: +3.48% at 5%, tip +10.49%")!.Problem, StringComparison.Ordinal);
        var random = new Random(369);
        int near = 0;
        for (int n = 0; n < 4000; n++)
        {
            double a = Math.Round(3 + 94 * random.NextDouble(), 2), high = Math.Round((random.NextDouble() - 0.5) * 1.4 * Math.Min(a, 100 - a), 2), tip = Math.Round((random.NextDouble() - 0.5) * 20, 2);
            var read = WingHeightRequest.In(FormattableString.Invariant($"heights: {high:+0.##;-0.##;0} % at {a} %, tip {tip:+0.##;-0.##;0} %"))!;
            if (read.Problem is not null) continue;
            var (knots, x, height) = read.Channel(1);
            // The Bezier points of each piece, from the knots that stand twice, and its slope at 2000 places.
            double[][] pieces = [[height[0], height[1], height[2], 0.5 * 0], [0, height[3], height[4], height[5]]];
            double join = height[2] + (height[3] - height[2]) * (knots[4] - x[2]) / (x[3] - x[2]);
            (pieces[0][3], pieces[1][0]) = (join, join);
            double most = 0;
            foreach (var (b, run) in new[] { (pieces[0], knots[4]), (pieces[1], 1 - knots[4]) })
                for (int k = 0; k <= 2000; k++)
                {
                    double t = k / 2000.0;
                    most = Math.Max(most, Math.Abs(3 * ((1 - t) * (1 - t) * (b[1] - b[0]) + 2 * t * (1 - t) * (b[2] - b[1]) + t * t * (b[3] - b[2])) / run));
                }
            if (most > 0.95) near++;
            Assert.True(most <= 1 + 1e-9, $"{read.Reading}: {Math.Atan(most) * 180 / Math.PI} degrees");
        }
        Assert.True(near > 20, $"only {near} came near the limit");
    }

    /// <summary>One answer to "which stated heights does this wing miss", for everything that offers or applies a wing for a person.</summary>
    [Fact]
    public void Misses_NamesOnlyWhatIsMissed()
    {
        const string asked = "gull: +2 % at 50 %, -1 % at 75 %, tip 0";
        Assert.Empty(WingHeightCheck.Misses(asked, Built(asked)));
        Assert.Empty(WingHeightCheck.Misses("a gull wing", Built(asked)));
        Assert.Equal(["asked +2.0 % (+9.0 mm) at 50 % (225 mm), got +1.4 % (+6.3 mm) at 46 % (207 mm)"], WingHeightCheck.Misses(asked, Built("gull: +1.4 % at 46 %, -1 % at 75 %, tip 0")));
        Assert.Single(WingHeightCheck.Misses("gull crest 20 mm at 600 mm from the root, tip 0", Built(asked)));
    }

    /// <summary>A number that is a height is no size, and the sizes beside it are still read.</summary>
    [Fact]
    public void TheReaderOfSizes_SeesTheRest()
    {
        var read = WingRequestReader.Read("surf, 90 kg rider, 10 to 20 kn, area 800 cm2, span under 900 mm. A gull with its crest 20 mm high at 180 mm from the root and the tips 4 % below the root. Root chord 120 mm.");
        Assert.Empty(read.Readings.Where(r => r.Unused is not null).Select(r => r.Words));
        Assert.Equal([120.0, 800.0, 900.0], read.Limits.Select(l => l.Value).Order());
        Assert.Contains("no height for the trough", Assert.Throws<ContractError>(() => WingRequestReader.Read("gull crest 3 % at 40 %, trough at 75 %")).Reason);
        Assert.Empty(WingRequestReader.Read(LongForm).Numbers);
    }
}
