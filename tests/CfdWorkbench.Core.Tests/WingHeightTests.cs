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
        ("a gull wing, the tips are flat", "?\"Flat tips\" can mean"),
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
    ];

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
                if (!check.Met) wrong.Add($"\"{line}\": {check.Words}");
                foreach (var p in check.Points)
                    if (Math.Abs(Height(source, p.AskedEta) - 100 * p.AskedShare) > 1e-4) wrong.Add($"\"{line}\": {Height(source, p.AskedEta)} % at {p.AskedEta}, not {100 * p.AskedShare}");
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
        })
        {
            string said = WingHeightRequest.ReadingOf(words) ?? "";
            Assert.Contains($"Not read as a height: \"{named}", said, StringComparison.Ordinal);
            Assert.DoesNotContain("You gave no height for the tip", said, StringComparison.Ordinal);
        }
        Assert.Contains("No height was read for the tip, so it stands 4.8 % below the root", WingHeightRequest.ReadingOf("Gull wing: crest 3 % at 40 %, tips a bit lower"), StringComparison.Ordinal);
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
        Assert.StartsWith("Your heights are missed: asked +2.0 % at 50 %, got +1.4 % at 46 %: missed; asked -1.0 % at 75 %, got -1.0 % at 75 %; asked 0.0 % at the tip, got 0.0 %.", Said(asked, "gull: +1.4 % at 46 %, -1 % at 75 %, tip 0"), StringComparison.Ordinal);
        Assert.Contains("It also turns at 10 % (+1.0 %) and 20 % (-1.0 %), which you did not ask for.", Said(asked, "gull: +1 % at 10 %, -1 % at 20 %, +2 % at 50 %, -1 % at 75 %, tip 0"), StringComparison.Ordinal);
        Assert.Contains("asked +2.0 % at 50 %, got 0.0 % at 50 %, and it has no crest: missed", Said(asked, ""), StringComparison.Ordinal);
        Assert.Contains("asked -2.0 % at the tip, got -1.5 %: missed", Said("crest 2 % at 50 %, tip -2 %", "crest 2 % at 50 %, tip -1.5 %"), StringComparison.Ordinal);
        Assert.StartsWith("Your heights are met: asked +20.0 mm at 180 mm, got +20.0 mm at 180 mm (+4.4 % at 40 %)", Said("crest +20 mm at 180 mm, tip 0", "crest +20 mm at 180 mm, tip 0"), StringComparison.Ordinal);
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
        StudioCommandOutcome Do(string command)
        {
            var parsed = StudioSlashCommandParser.Parse(command);
            Assert.True(parsed.IsValid, parsed.ErrorMessage);
            return StudioEditExecutor.ExecuteEdit(session, (StudioSlashCommand.Edit)parsed.Command!);
        }
        foreach (string heights in new[] { "50% +2%, 75% -1%, tip 0", "straight panels, 50% +2%, 75% -1%, tip 0", "crest 20 mm at 180 mm, tip 4 % below the root" })
        {
            var said = Do("/edit height " + heights);
            Assert.True(said.Succeeded, said.ReceiptLine);
            Assert.Contains("Your heights are met:", said.ReceiptLine, StringComparison.Ordinal);
            byte[] now = session.Snapshot().Source;
            Assert.Equal(MultiSectionRecipeSeeder.EmitFoilDsl(spec with { Heights = WingHeightRequest.In("heights: " + heights) }).SurfaceHash, FoilSource.Parse(now).SurfaceHash);
        }
        Assert.Equal(StudioSlashCommandParser.SyntaxErrorCode, StudioSlashCommandParser.Parse("/edit height").ErrorCode);
        Assert.Contains("no height for the trough", StudioSlashCommandParser.Parse("/edit height crest 2% at 40%, trough at 70%").ErrorMessage);
        byte[] before = session.Snapshot().Source;
        var refused = Do("/edit height crest 20 mm at 700 mm from the root, tip 0");
        Assert.True(!refused.Succeeded && refused.ReceiptLine.Contains("is not on this wing", StringComparison.Ordinal), refused.ReceiptLine);
        Assert.Equal(before, session.Snapshot().Source);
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
