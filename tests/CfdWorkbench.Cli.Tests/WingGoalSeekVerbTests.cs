using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using CfdWorkbench.Cli;
using CfdWorkbench.Core;
using CfdWorkbench.Core.Assistant;
using CfdWorkbench.Core.WingDesign;

internal static class WingGoalSeekVerbTests
{
    public static async Task<int> RunAsync(string[]? only = null)
    {
        int failures = 0;

        void Pass(string name) => Console.WriteLine($"PASS {name}");
        void Fail(string name, Exception ex)
        {
            Console.WriteLine($"FAIL {name} {ex.GetType().Name}: {ex.Message}");
            failures++;
        }

        async Task RunCheck(string name, Func<Task> body)
        {
            if (only != null && !only.Any(p => name.StartsWith(p, StringComparison.Ordinal))) return;
            try { await body(); Pass(name); }
            catch (Exception ex) { Fail(name, ex); }
        }

        await RunCheck("Cli_WingRequest_Matrix_SavedRequestIsTheRequest", async () =>
        {
            string dir = TestTemp.NewDirectory("wing-request-matrix-");
            try
            {
                var (faults, cells) = await WingRequestMatrix.RunAsync(dir);
                Console.WriteLine($"  request matrix: {WingRequestMatrix.Items.Length} items, {cells} comparisons, {faults.Count} faults");
                if (faults.Count > 0) throw new Exception($"{faults.Count} of {cells}: " + string.Join("\n  ", faults.Take(40)));
            }
            finally { if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true); }
        });

        await RunCheck("Cli_WingRequest_SavedTaperKeepsItsFlag", async () =>
        {
            string dir = TestTemp.NewDirectory("wing-taper-saved-");
            try
            {
                string brief = Path.Combine(dir, "brief.json");
                using (JsonDocument.Parse(await WingRequestMatrix.Json("brief", ["--discipline", "surf", "--taper", "0.35", "--prompt", "90 kg rider, 10 to 18 kn, tip chord at least 42% of root", "--out", brief]))) { }
                using var d = JsonDocument.Parse(await WingRequestMatrix.Json("strategize", ["--brief", brief, "--candidates", "2"]));
                var wing = WingRequestMatrix.WingOf(d.RootElement.GetProperty("candidates")[0]);
                if (wing.Share > 37) throw new Exception($"The overridden bound is back: the tip is {wing.Share:0.0} % of the root chord.");
            }
            finally { Directory.Delete(dir, recursive: true); }
        });

        await RunCheck("Cli_WingRequest_ArchIsUsedOnlyWhenAWingHasIt", async () =>
        {
            string dir = TestTemp.NewDirectory("wing-arch-offered-");
            try
            {
                string strategy = Path.Combine(dir, "race.json");
                using (JsonDocument.Parse(await WingRequestMatrix.Json("strategize", ["--discipline", "wingfoil-race", "--load-n", "900", "--speeds-kn", "14,18", "--candidates", "2", "--out", strategy]))) { }
                foreach (string candidates in new[] { "2", "4" })
                {
                    using var d = JsonDocument.Parse(await WingRequestMatrix.Json("goal-seek", ["--strategy", strategy, "--prompt", "gull wing", "--candidates", candidates, "--max-evals", "1"]));
                    int gulls = d.RootElement.GetProperty("candidates").EnumerateArray().Count(c => c.GetProperty("archFamily").GetInt32() == (int)ArchFamily.CrestedGull);
                    var receipt = d.RootElement.GetProperty("promptNumbers").EnumerateArray().Single(n => n.GetProperty("words").GetString() == "gull wing");
                    if (gulls > 0 != (candidates == "4") || receipt.GetProperty("used").GetBoolean() != gulls > 0)
                        throw new Exception($"{candidates} candidates, {gulls} gulls, and the receipt says: {receipt}");
                }
                // Later words take the gull away again, also from a saved strategy.
                string gull = Path.Combine(dir, "gull.json");
                using (JsonDocument.Parse(await WingRequestMatrix.Json("strategize", ["--discipline", "surf", "--prompt", "90 kg rider, 10 to 18 kn, gull wing", "--candidates", "2", "--out", gull]))) { }
                using var none = JsonDocument.Parse(await WingRequestMatrix.Json("goal-seek", ["--strategy", gull, "--prompt", "no gull please", "--max-evals", "1"]));
                if (none.RootElement.GetProperty("candidates").EnumerateArray().Any(c => c.GetProperty("archFamily").GetInt32() == (int)ArchFamily.CrestedGull)
                    || none.RootElement.GetProperty("promptNumbers").EnumerateArray().Any(n => n.GetProperty("message").GetString()!.Contains("gull", StringComparison.Ordinal)))
                    throw new Exception("The later words refuse the gull: " + none.RootElement.GetProperty("promptNumbers"));
            }
            finally { Directory.Delete(dir, recursive: true); }
        });

        await RunCheck("Cli_WingPrompt_AllCe333b9fdLimits_BuiltValuesAndFlagsWin", async () =>
        {
            // Every limit read by ce333b9fd tested by what is BUILT (WingEstimates.From / TipCornerState.Of),
            // never by comparing two paths that could share a fault: words, flags-win, and saved brief.
            string dir = TestTemp.NewDirectory("wing-limits-built-");
            try
            {
                async Task<(WingEstimates Est, TipCornerState? Corners)> BuildWing(string tag, params string[] cliArgs)
                {
                    string outDir = Path.Combine(dir, tag);
                    var w = new StringWriter();
                    string[] prefix = cliArgs.Contains("--brief") ? ["wing", "goal-seek"] : ["wing", "goal-seek", "--discipline", "surf"];
                    int exit = await Cli.RunAsync([.. prefix, "--candidates", "2", "--seed", "42", "--out-dir", outDir, .. cliArgs], w);
                    if (exit != 0) throw new Exception($"{tag}: exit {exit}: {w}");
                    string foil = Directory.GetFiles(outDir, "*.foil").OrderBy(f => f, StringComparer.Ordinal).FirstOrDefault()
                        ?? throw new Exception($"{tag}: no .foil emitted: {w}");
                    byte[] bytes = await File.ReadAllBytesAsync(foil);
                    return (WingEstimates.From(bytes, "check", 0), TipCornerState.Of(bytes));
                }

                async Task<(WingEstimates Est, TipCornerState? Corners)> BuildViaSavedBrief(string tag, string prompt, params string[] briefFlags)
                {
                    string briefPath = Path.Combine(dir, tag + "-brief.json");
                    var bw = new StringWriter();
                    int bexit = await Cli.RunAsync(["wing", "brief", "--discipline", "surf", .. briefFlags, "--prompt", prompt, "--out", briefPath, "--json"], bw);
                    if (bexit != 0) throw new Exception($"{tag} brief: exit {bexit}: {bw}");
                    return await BuildWing(tag + "-from-brief", "--brief", briefPath);
                }

                const string basePrompt = "surf, 90 kg rider, 10 to 18 kn";

                // 1. Span upper (under 860 mm)
                var (spUp, _) = await BuildWing("sp-up", "--prompt", basePrompt + ", area 800 cm2, span under 860 mm");
                if (!(spUp.OverallSpanMeters * 1000 < 860.0)) throw new Exception($"Span upper words failed: {spUp.OverallSpanMeters * 1000:0.0} mm");
                var (spUpFlag, _) = await BuildWing("sp-up-flag", "--max-span-m", "0.80", "--prompt", basePrompt + ", area 800 cm2, span under 860 mm");
                if (!(spUpFlag.OverallSpanMeters * 1000 <= 800.5)) throw new Exception($"Span upper flag-win failed: {spUpFlag.OverallSpanMeters * 1000:0.0} mm");
                var (spUpSaved, _) = await BuildViaSavedBrief("sp-up-saved", basePrompt + ", area 800 cm2, span under 860 mm");
                if (!(spUpSaved.OverallSpanMeters * 1000 < 860.0)) throw new Exception($"Span upper saved brief failed: {spUpSaved.OverallSpanMeters * 1000:0.0} mm");

                // 2. Span lower (at least 950 mm)
                var (spLo, _) = await BuildWing("sp-lo", "--prompt", basePrompt + ", area 850 cm2, span at least 950 mm");
                if (!(spLo.OverallSpanMeters * 1000 >= 949.5)) throw new Exception($"Span lower words failed: {spLo.OverallSpanMeters * 1000:0.0} mm");
                var (spLoFlag, _) = await BuildWing("sp-lo-flag", "--max-span-m", "0.84", "--prompt", basePrompt + ", area 850 cm2, span at least 950 mm");
                if (!(spLoFlag.OverallSpanMeters * 1000 <= 840.5)) throw new Exception($"Span lower flag-win failed: {spLoFlag.OverallSpanMeters * 1000:0.0} mm");
                var (spLoSaved, _) = await BuildViaSavedBrief("sp-lo-saved", basePrompt + ", area 850 cm2, span at least 950 mm");
                if (!(spLoSaved.OverallSpanMeters * 1000 >= 949.5)) throw new Exception($"Span lower saved brief failed: {spLoSaved.OverallSpanMeters * 1000:0.0} mm");

                // 3. Span range (820 to 860 mm)
                var (spRng, _) = await BuildWing("sp-rng", "--prompt", basePrompt + ", area 800 cm2, span 820 to 860 mm");
                if (!(spRng.OverallSpanMeters * 1000 >= 819.5 && spRng.OverallSpanMeters * 1000 <= 860.5))
                    throw new Exception($"Span range words failed: {spRng.OverallSpanMeters * 1000:0.0} mm");
                var (spRngFlag, _) = await BuildWing("sp-rng-flag", "--max-span-m", "0.78", "--prompt", basePrompt + ", area 800 cm2, span 820 to 860 mm");
                if (!(spRngFlag.OverallSpanMeters * 1000 <= 780.5)) throw new Exception($"Span range flag-win failed: {spRngFlag.OverallSpanMeters * 1000:0.0} mm");
                var (spRngSaved, _) = await BuildViaSavedBrief("sp-rng-saved", basePrompt + ", area 800 cm2, span 820 to 860 mm");
                if (!(spRngSaved.OverallSpanMeters * 1000 >= 819.5 && spRngSaved.OverallSpanMeters * 1000 <= 860.5))
                    throw new Exception($"Span range saved brief failed: {spRngSaved.OverallSpanMeters * 1000:0.0} mm");

                // 4. Area upper (under 820 cm2)
                var (arUp, _) = await BuildWing("ar-up", "--prompt", basePrompt + ", area under 820 cm2");
                if (!(arUp.AreaSquareMeters * 1e4 < 820.0)) throw new Exception($"Area upper words failed: {arUp.AreaSquareMeters * 1e4:0.0} cm2");
                var (arUpFlag, _) = await BuildWing("ar-up-flag", "--area-cm2", "920", "--prompt", basePrompt + ", area under 820 cm2");
                if (!(Math.Abs(arUpFlag.AreaSquareMeters * 1e4 - 920.0) < 2.0)) throw new Exception($"Area upper flag-win failed: {arUpFlag.AreaSquareMeters * 1e4:0.0} cm2");
                var (arUpSaved, _) = await BuildViaSavedBrief("ar-up-saved", basePrompt + ", area under 820 cm2");
                if (!(arUpSaved.AreaSquareMeters * 1e4 < 820.0)) throw new Exception($"Area upper saved brief failed: {arUpSaved.AreaSquareMeters * 1e4:0.0} cm2");

                // 5. Area lower (at least 930 cm2)
                var (arLo, _) = await BuildWing("ar-lo", "--prompt", basePrompt + ", area at least 930 cm2");
                if (!(arLo.AreaSquareMeters * 1e4 >= 929.5)) throw new Exception($"Area lower words failed: {arLo.AreaSquareMeters * 1e4:0.0} cm2");
                var (arLoFlag, _) = await BuildWing("ar-lo-flag", "--area-cm2", "780", "--prompt", basePrompt + ", area at least 930 cm2");
                if (!(Math.Abs(arLoFlag.AreaSquareMeters * 1e4 - 780.0) < 2.0)) throw new Exception($"Area lower flag-win failed: {arLoFlag.AreaSquareMeters * 1e4:0.0} cm2");
                var (arLoSaved, _) = await BuildViaSavedBrief("ar-lo-saved", basePrompt + ", area at least 930 cm2");
                if (!(arLoSaved.AreaSquareMeters * 1e4 >= 929.5)) throw new Exception($"Area lower saved brief failed: {arLoSaved.AreaSquareMeters * 1e4:0.0} cm2");

                // 6. Area range (760 to 820 cm2)
                var (arRng, _) = await BuildWing("ar-rng", "--prompt", basePrompt + ", area 760 to 820 cm2");
                if (!(arRng.AreaSquareMeters * 1e4 >= 759.5 && arRng.AreaSquareMeters * 1e4 <= 820.5))
                    throw new Exception($"Area range words failed: {arRng.AreaSquareMeters * 1e4:0.0} cm2");
                var (arRngFlag, _) = await BuildWing("ar-rng-flag", "--area-cm2", "920", "--prompt", basePrompt + ", area 760 to 820 cm2");
                if (!(Math.Abs(arRngFlag.AreaSquareMeters * 1e4 - 920.0) < 2.0)) throw new Exception($"Area range flag-win failed: {arRngFlag.AreaSquareMeters * 1e4:0.0} cm2");
                var (arRngSaved, _) = await BuildViaSavedBrief("ar-rng-saved", basePrompt + ", area 760 to 820 cm2");
                if (!(arRngSaved.AreaSquareMeters * 1e4 >= 759.5 && arRngSaved.AreaSquareMeters * 1e4 <= 820.5))
                    throw new Exception($"Area range saved brief failed: {arRngSaved.AreaSquareMeters * 1e4:0.0} cm2");

                // 7. Tip chord ratio bounds: upper (under 22 %), lower (at least 42 %), range (20 to 25 %)
                var (trUp, _) = await BuildWing("tr-up", "--prompt", basePrompt + ", area 850 cm2, tip chord under 22 % of root");
                double trUpPct = 100 * trUp.TipChordBeforeRoundingMeters / trUp.RootChordMeters;
                if (!(trUpPct < 22.0)) throw new Exception($"Tip ratio upper words failed: {trUpPct:0.0} %");
                var (trUpFlag, _) = await BuildWing("tr-up-flag", "--taper", "0.35", "--prompt", basePrompt + ", area 850 cm2, tip chord under 22 % of root");
                double trUpFlagPct = 100 * trUpFlag.TipChordBeforeRoundingMeters / trUpFlag.RootChordMeters;
                if (!(trUpFlagPct > 28.0)) throw new Exception($"Tip ratio upper flag-win failed: {trUpFlagPct:0.0} %");
                var (trUpSaved, _) = await BuildViaSavedBrief("tr-up-saved", basePrompt + ", area 850 cm2, tip chord under 22 % of root");
                double trUpSavedPct = 100 * trUpSaved.TipChordBeforeRoundingMeters / trUpSaved.RootChordMeters;
                if (!(trUpSavedPct < 22.0)) throw new Exception($"Tip ratio upper saved brief failed: {trUpSavedPct:0.0} %");

                var (trLo, _) = await BuildWing("tr-lo", "--prompt", basePrompt + ", area 850 cm2, tip chord at least 42 % of root");
                double trLoPct = 100 * trLo.TipChordBeforeRoundingMeters / trLo.RootChordMeters;
                if (!(trLoPct >= 41.9)) throw new Exception($"Tip ratio lower words failed: {trLoPct:0.0} %");
                var (trLoFlag, _) = await BuildWing("tr-lo-flag", "--taper", "0.25", "--prompt", basePrompt + ", area 850 cm2, tip chord at least 42 % of root");
                double trLoFlagPct = 100 * trLoFlag.TipChordBeforeRoundingMeters / trLoFlag.RootChordMeters;
                if (!(trLoFlagPct < 32.0)) throw new Exception($"Tip ratio lower flag-win failed: {trLoFlagPct:0.0} %");
                var (trLoSaved, _) = await BuildViaSavedBrief("tr-lo-saved", basePrompt + ", area 850 cm2, tip chord at least 42 % of root");
                double trLoSavedPct = 100 * trLoSaved.TipChordBeforeRoundingMeters / trLoSaved.RootChordMeters;
                if (!(trLoSavedPct >= 41.9)) throw new Exception($"Tip ratio lower saved brief failed: {trLoSavedPct:0.0} %");

                var (trRng, _) = await BuildWing("tr-rng", "--prompt", basePrompt + ", area 850 cm2, tip chord 20 to 25 % of root");
                double trRngPct = 100 * trRng.TipChordBeforeRoundingMeters / trRng.RootChordMeters;
                if (!(trRngPct >= 19.9 && trRngPct <= 25.1)) throw new Exception($"Tip ratio range words failed: {trRngPct:0.0} %");
                var (trRngSaved, _) = await BuildViaSavedBrief("tr-rng-saved", basePrompt + ", area 850 cm2, tip chord 20 to 25 % of root");
                double trRngSavedPct = 100 * trRngSaved.TipChordBeforeRoundingMeters / trRngSaved.RootChordMeters;
                if (!(trRngSavedPct >= 19.9 && trRngSavedPct <= 25.1)) throw new Exception($"Tip ratio range saved brief failed: {trRngSavedPct:0.0} %");

                // 8. Tip chord mm bound (at least 48 mm) + --taper flag wins
                var (tcLo, _) = await BuildWing("tc-lo", "--prompt", basePrompt + ", area 900 cm2, tip chord at least 48 mm");
                if (!(tcLo.TipChordBeforeRoundingMeters * 1000 >= 47.8)) throw new Exception($"Tip chord mm words failed: {tcLo.TipChordBeforeRoundingMeters * 1000:0.0} mm");
                var (tcLoFlag, _) = await BuildWing("tc-lo-flag", "--taper", "0.20", "--prompt", basePrompt + ", area 900 cm2, tip chord at least 48 mm");
                if (!(tcLoFlag.TipChordBeforeRoundingMeters * 1000 < 36.0)) throw new Exception($"Tip chord mm flag-win failed: {tcLoFlag.TipChordBeforeRoundingMeters * 1000:0.0} mm");
                var (tcLoSaved, _) = await BuildViaSavedBrief("tc-lo-saved", basePrompt + ", area 900 cm2, tip chord at least 48 mm");
                if (!(tcLoSaved.TipChordBeforeRoundingMeters * 1000 >= 47.8)) throw new Exception($"Tip chord mm saved brief failed: {tcLoSaved.TipChordBeforeRoundingMeters * 1000:0.0} mm");

                // 9. Root chord mm (at most 115 mm and at least 145 mm)
                var (rcUp, _) = await BuildWing("rc-up", "--prompt", basePrompt + ", area 800 cm2, root chord at most 115 mm");
                if (!(rcUp.RootChordMeters * 1000 <= 115.2)) throw new Exception($"Root chord upper words failed: {rcUp.RootChordMeters * 1000:0.0} mm");
                var (rcUpSaved, _) = await BuildViaSavedBrief("rc-up-saved", basePrompt + ", area 800 cm2, root chord at most 115 mm");
                if (!(rcUpSaved.RootChordMeters * 1000 <= 115.2)) throw new Exception($"Root chord upper saved brief failed: {rcUpSaved.RootChordMeters * 1000:0.0} mm");

                var (rcLo, _) = await BuildWing("rc-lo", "--prompt", basePrompt + ", area 900 cm2, root chord at least 145 mm");
                if (!(rcLo.RootChordMeters * 1000 >= 144.8)) throw new Exception($"Root chord lower words failed: {rcLo.RootChordMeters * 1000:0.0} mm");
                var (rcLoSaved, _) = await BuildViaSavedBrief("rc-lo-saved", basePrompt + ", area 900 cm2, root chord at least 145 mm");
                if (!(rcLoSaved.RootChordMeters * 1000 >= 144.8)) throw new Exception($"Root chord lower saved brief failed: {rcLoSaved.RootChordMeters * 1000:0.0} mm");

                // 10. Aspect ratio (at least 9.5, and range 7.5 to 8.0) + --max-span-m / --area-cm2 flag wins
                var (aspLo, _) = await BuildWing("asp-lo", "--prompt", basePrompt + ", area 800 cm2, aspect ratio at least 9.5");
                if (!(aspLo.AspectRatio >= 9.48)) throw new Exception($"AR lower words failed: {aspLo.AspectRatio:0.00}");
                var (aspLoFlag, _) = await BuildWing("asp-lo-flag", "--max-span-m", "0.80", "--prompt", basePrompt + ", area 800 cm2, aspect ratio at least 9.5");
                if (!(aspLoFlag.AspectRatio < 8.5)) throw new Exception($"AR lower flag-win failed: {aspLoFlag.AspectRatio:0.00}");
                var (aspLoSaved, _) = await BuildViaSavedBrief("asp-lo-saved", basePrompt + ", area 800 cm2, aspect ratio at least 9.5");
                if (!(aspLoSaved.AspectRatio >= 9.48)) throw new Exception($"AR lower saved brief failed: {aspLoSaved.AspectRatio:0.00}");

                var (aspRng, _) = await BuildWing("asp-rng", "--prompt", basePrompt + ", area 850 cm2, aspect ratio 7.5 to 8.0");
                if (!(aspRng.AspectRatio >= 7.48 && aspRng.AspectRatio <= 8.02)) throw new Exception($"AR range words failed: {aspRng.AspectRatio:0.00}");
                var (aspRngSaved, _) = await BuildViaSavedBrief("asp-rng-saved", basePrompt + ", area 850 cm2, aspect ratio 7.5 to 8.0");
                if (!(aspRngSaved.AspectRatio >= 7.48 && aspRngSaved.AspectRatio <= 8.02)) throw new Exception($"AR range saved brief failed: {aspRngSaved.AspectRatio:0.00}");

                // 11. Given corner radii (leading 2.6 mm, trailing 2.2 mm — fits tapered max ~2.73 mm and strictly exceeds plain-rounded ~2.47 mm & sharp 0 mm) on words & saved brief
                async Task<TipCornerState?> BuildTaperedCorners(string tag, params string[] cliArgs)
                {
                    string outDir = Path.Combine(dir, tag);
                    var w = new StringWriter();
                    string[] prefix = cliArgs.Contains("--brief") ? ["wing", "goal-seek"] : ["wing", "goal-seek", "--discipline", "wingfoil-freeride"];
                    int exit = await Cli.RunAsync([.. prefix, "--candidates", "2", "--seed", "42", "--out-dir", outDir, .. cliArgs], w);
                    if (exit != 0) throw new Exception($"{tag}: exit {exit}: {w}");
                    string foil = Path.Combine(outDir, "dihedral-cruiser.foil");
                    if (!File.Exists(foil)) throw new Exception($"{tag}: missing dihedral-cruiser.foil: {w}");
                    return TipCornerState.Of(await File.ReadAllBytesAsync(foil));
                }
                const string corPrompt = "90 kg rider, 10 to 18 kn, area 900 cm2, tip chord 30 % of root, rounded tips, leading corner radius 2.6 mm, trailing corner radius 2.2 mm";
                var corWords = await BuildTaperedCorners("cor-words", "--prompt", corPrompt);
                if (corWords is not { LeadingRadiusMeters: >= 0.00259, TrailingRadiusMeters: >= 0.00219 })
                    throw new Exception($"Corner radii words failed: {corWords}");
                string corBrief = Path.Combine(dir, "cor-saved-brief.json");
                var corBw = new StringWriter();
                if (await Cli.RunAsync(["wing", "brief", "--discipline", "wingfoil-freeride", "--prompt", corPrompt, "--out", corBrief, "--json"], corBw) != 0)
                    throw new Exception($"cor brief failed: {corBw}");
                var corSaved = await BuildTaperedCorners("cor-saved", "--brief", corBrief);
                if (corSaved is not { LeadingRadiusMeters: >= 0.00259, TrailingRadiusMeters: >= 0.00219 })
                    throw new Exception($"Corner radii saved brief failed: {corSaved}");
            }
            finally { if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true); }
        });

        await RunCheck("Cli_WingPrompt_StrategyShapeHonestAndBriefReadOnce", async () =>
        {
            const int ShearedEllipseId = (int)PlanformOutline.ShearedEllipse;
            const int CrestedGullId = (int)ArchFamily.CrestedGull;
            string dir = TestTemp.NewDirectory("wing-strat-shape-");
            try
            {
                string stratPath = Path.Combine(dir, "strat.json");
                string briefPath = Path.Combine(dir, "brief.json");
                var w = new StringWriter();
                if (await Cli.RunAsync(["wing", "strategize", "--discipline", "surf", "--load-n", "850", "--speeds-kn", "10,14,18", "--candidates", "2", "--out", stratPath, "--json"], w) != 0)
                    throw new Exception("setup strat: " + w);
                w.GetStringBuilder().Clear();
                if (await Cli.RunAsync(["wing", "brief", "--discipline", "surf", "--load-n", "850", "--speeds-kn", "10,14,18", "--out", briefPath, "--json"], w) != 0)
                    throw new Exception("setup brief: " + w);

                // Part A: goal-seek --strategy ... --prompt "an ellipse" must NEVER claim "used as outline" while keeping the old non-ellipse strategy.
                string stratOutDir = Path.Combine(dir, "strat-ellipse");
                using (var d = await PromptJson("goal-seek", ["--strategy", stratPath, "--prompt", "an ellipse", "--out-dir", stratOutDir]))
                {
                    var nums = d.RootElement.GetProperty("promptNumbers").EnumerateArray().ToArray();
                    bool claimedUsed = nums.Any(n => n.GetProperty("used").GetBoolean() && n.GetProperty("message").GetString()!.Contains("used as outline", StringComparison.OrdinalIgnoreCase));
                    int firstOutline = d.RootElement.GetProperty("candidates")[0].GetProperty("planformOutline").GetInt32();
                    if (claimedUsed && firstOutline != ShearedEllipseId)
                        throw new Exception($"Claimed 'used as outline' while keeping old strategy outline {firstOutline}");
                    if (firstOutline != ShearedEllipseId || !File.Exists(Path.Combine(stratOutDir, "sheared-ellipse-carve.foil")))
                        throw new Exception($"Expected --strategy --prompt 'an ellipse' to build sheared-ellipse-carve, got outline={firstOutline}");
                }

                // Gull on --strategy too
                using (var dg = await PromptJson("goal-seek", ["--strategy", stratPath, "--prompt", "gull wing"]))
                {
                    if (dg.RootElement.GetProperty("candidates")[0].GetProperty("archFamily").GetInt32() != CrestedGullId)
                        throw new Exception("Expected --strategy --prompt 'gull wing' to build CrestedGull");
                }

                // Part B: --brief with a shape-only prompt is read ONCE, never twice.
                Interlocked.Exchange(ref WingGoalSeekVerb.PromptReadsForTest, 0);
                using (var db = await PromptJson("goal-seek", ["--brief", briefPath, "--prompt", "an ellipse"]))
                {
                    int reads = Volatile.Read(ref WingGoalSeekVerb.PromptReadsForTest);
                    if (reads != 1)
                        throw new Exception($"Expected shape-only prompt with --brief to be read once, but ReadPrompt ran {reads} times");
                    if (db.RootElement.GetProperty("candidates")[0].GetProperty("planformOutline").GetInt32() != ShearedEllipseId)
                        throw new Exception("Expected --brief --prompt 'an ellipse' to build ShearedEllipse");
                }
            }
            finally { if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true); }
        });

        await RunCheck("Cli_WingPrompt_ShapeAndNumbersMatrix", async () =>
        {
            // 14-prompt matrix pairing shape (ellipse, gull, both, heights, refusals, product names, quotes) with numbers, water, flags-win, and saved briefs.
            double saltSal = DisciplinePresets.DefaultSaltWater15C.SalinityGPerKg;
            const double G = 9.80665;
            const int ShearedEllipseId = (int)PlanformOutline.ShearedEllipse;
            const int CrestedGullId = (int)ArchFamily.CrestedGull;
            string dir = TestTemp.NewDirectory("wing-shape-matrix-");
            try
            {
                // 1. Ellipse + full numbers + salt water
                using (var d = await PromptJson("goal-seek", ["--discipline", "surf", "--prompt", "surf, 90 kg rider, 22 °C sea water, 10 to 20 kn, area 800 cm2, span under 890 mm. An ellipse."]))
                {
                    var b = d.RootElement.GetProperty("brief");
                    Equal(90 * G, b.GetProperty("loadN").GetDouble(), "M1 load");
                    Equal(22, b.GetProperty("water").GetProperty("temperatureC").GetDouble(), "M1 temp");
                    Equal(saltSal, b.GetProperty("water").GetProperty("salinityGPerKg").GetDouble(), "M1 salt");
                    Equal(0.08, b.GetProperty("targetAreaM2").GetDouble(), "M1 area");
                    Equal(0.889, b.GetProperty("maxSpanM").GetDouble(), "M1 span");
                    if (d.RootElement.GetProperty("candidates")[0].GetProperty("planformOutline").GetInt32() != ShearedEllipseId)
                        throw new Exception("M1 expected ShearedEllipse");
                    var n = d.RootElement.GetProperty("promptNumbers").EnumerateArray().ToArray();
                    Notice(n, "90 kg rider", true, "--prompt", "used as --mass-kg 90");
                    Notice(n, "22", true, "--prompt", "used as --water-temp 22");
                    Notice(n, "sea water", true, "--prompt", "used as --water salt");
                    Notice(n, "10 to 20 kn", true, "--prompt", "used as --speeds-kn 10,20");
                    Notice(n, "area 800 cm2", true, "--prompt", "used as --area-cm2 800");
                    Notice(n, "span under 890 mm", true, "--prompt", "used as --max-span-m 0.889");
                    Notice(n, "ellipse", true, "--prompt", "used as outline:", "Sheared Ellipse Carve");
                }

                // 2. Gull + 5% gull height + numbers + fresh water
                using (var d = await PromptJson("goal-seek", ["--discipline", "surf", "--prompt", "90 kg rider, fresh water at 18 C, 10 to 20 kn, area 800 cm2, span under 890 mm. On the gull go with 5%."]))
                {
                    var b = d.RootElement.GetProperty("brief");
                    Equal(90 * G, b.GetProperty("loadN").GetDouble(), "M2 load");
                    Equal(18, b.GetProperty("water").GetProperty("temperatureC").GetDouble(), "M2 temp");
                    Equal(0, b.GetProperty("water").GetProperty("salinityGPerKg").GetDouble(), "M2 fresh");
                    Equal(0.889, b.GetProperty("maxSpanM").GetDouble(), "M2 span");
                    if (d.RootElement.GetProperty("candidates")[0].GetProperty("archFamily").GetInt32() != CrestedGullId)
                        throw new Exception("M2 expected CrestedGull");
                    var n = d.RootElement.GetProperty("promptNumbers").EnumerateArray().ToArray();
                    Notice(n, "5%", true, "--prompt", "used:", "5 %");
                    Notice(n, "gull", true, "--prompt", "used as arch:", "gull");
                    Notice(n, "fresh water", true, "--prompt", "used as --water fresh");
                    Notice(n, "18 C", true, "--prompt", "used as --water-temp 18");
                }

                // 3. Both sheared ellipse + 5% gull + rounded tips + numbers
                using (var d = await PromptJson("goal-seek", ["--discipline", "surf", "--prompt", "surf, 85 kg rider, 20 C salt water, 10 to 18 kn, area 850 cm2, span under 920 mm. A sheared ellipse with a straight trailing edge, a round tip and a 5 percent gull."]))
                {
                    var b = d.RootElement.GetProperty("brief");
                    Equal(85 * G, b.GetProperty("loadN").GetDouble(), "M3 load");
                    Equal(0.085, b.GetProperty("targetAreaM2").GetDouble(), "M3 area");
                    Equal(0.919, b.GetProperty("maxSpanM").GetDouble(), "M3 span");
                    var c0 = d.RootElement.GetProperty("candidates")[0];
                    if (c0.GetProperty("planformOutline").GetInt32() != ShearedEllipseId || c0.GetProperty("archFamily").GetInt32() != CrestedGullId)
                        throw new Exception("M3 expected ShearedEllipse + CrestedGull");
                    var n = d.RootElement.GetProperty("promptNumbers").EnumerateArray().ToArray();
                    Notice(n, "5 percent", true, "--prompt", "used:", "5 %");
                    Notice(n, "ellipse", true, "--prompt", "used as outline:", "Sheared Ellipse Carve");
                    Notice(n, "gull", true, "--prompt", "used as arch:", "gull");
                }

                // 4. Gull + non-5% gull height (10%) + numbers
                using (var d = await PromptJson("strategize", ["--discipline", "surf", "--prompt", "90 kg rider, 10 to 20 kn, area 800 cm2, span at most 900 mm. A 10 percent gull."]))
                {
                    Equal(0.9, d.RootElement.GetProperty("brief").GetProperty("maxSpanM").GetDouble(), "M4 span");
                    if (d.RootElement.GetProperty("candidates")[0].GetProperty("archFamily").GetInt32() != CrestedGullId)
                        throw new Exception("M4 expected CrestedGull");
                    var n = d.RootElement.GetProperty("promptNumbers").EnumerateArray().ToArray();
                    Notice(n, "10 percent", false, null, "not used:", "5 %");
                    Notice(n, "gull", true, "--prompt", "used as arch:", "gull");
                    Notice(n, "span at most 900 mm", true, "--prompt", "used as --max-span-m 0.9");
                }

                // 5. Ellipse + flags win over prompt numbers and water
                using (var d = await PromptJson("strategize", ["--discipline", "surf", "--mass-kg", "75", "--area-cm2", "750", "--max-span-m", "0.85", "--water", "fresh", "--water-temp", "16", "--speeds-kn", "11,15,19", "--prompt", "90 kg rider, 22 C sea water, 10 to 20 kn, area 800 cm2, span under 890 mm. An elliptical outline."]))
                {
                    var b = d.RootElement.GetProperty("brief");
                    Equal(75 * G, b.GetProperty("loadN").GetDouble(), "M5 flag load");
                    Equal(0.075, b.GetProperty("targetAreaM2").GetDouble(), "M5 flag area");
                    Equal(0.85, b.GetProperty("maxSpanM").GetDouble(), "M5 flag span");
                    Equal(16, b.GetProperty("water").GetProperty("temperatureC").GetDouble(), "M5 flag temp");
                    Equal(0, b.GetProperty("water").GetProperty("salinityGPerKg").GetDouble(), "M5 flag fresh");
                    if (d.RootElement.GetProperty("candidates")[0].GetProperty("planformOutline").GetInt32() != ShearedEllipseId)
                        throw new Exception("M5 expected ShearedEllipse with winning flags");
                    var n = d.RootElement.GetProperty("promptNumbers").EnumerateArray().ToArray();
                    foreach (string flag in new[] { "--mass-kg", "--area-cm2", "--max-span-m", "--water", "--water-temp", "--speeds-kn" })
                        if (!n.Any(x => !x.GetProperty("used").GetBoolean() && x.GetProperty("source").GetString() == flag))
                            throw new Exception($"M5 missing blocked receipt for {flag}");
                    Notice(n, "elliptical outline", true, "--prompt", "used as outline:", "Sheared Ellipse Carve");
                }

                // 6. Gull + flags beat out-of-range prompt numbers and brackish water
                using (var d = await PromptJson("strategize", ["--discipline", "surf", "--area-cm2", "800", "--water", "salt", "--water-temp", "20", "--speeds-kn", "10,14,18", "--prompt", "area 99999 cm2; brackish water at 51 C; gull wing"]))
                {
                    var b = d.RootElement.GetProperty("brief");
                    Equal(0.08, b.GetProperty("targetAreaM2").GetDouble(), "M6 flag area");
                    Equal(20, b.GetProperty("water").GetProperty("temperatureC").GetDouble(), "M6 flag temp");
                    Equal(saltSal, b.GetProperty("water").GetProperty("salinityGPerKg").GetDouble(), "M6 flag salt");
                    if (d.RootElement.GetProperty("candidates")[0].GetProperty("archFamily").GetInt32() != CrestedGullId)
                        throw new Exception("M6 expected CrestedGull");
                    var n = d.RootElement.GetProperty("promptNumbers").EnumerateArray().ToArray();
                    Notice(n, "area 99999 cm2", false, "--area-cm2", "not used: your --area-cm2 counts");
                    Notice(n, "brackish water", false, "--water", "not used: your --water counts");
                    Notice(n, "51 C", false, "--water-temp", "not used: your --water-temp counts");
                    Notice(n, "gull wing", true, "--prompt", "used as arch:", "gull");
                }

                // 7. Ellipse + size limits (AR, root chord, corner radius) + truly unsupported (root thickness, cavitation)
                using (var d = await PromptJson("strategize", ["--discipline", "surf", "--prompt", "90 kg rider, 10 to 18 kn, area 820 cm2, aspect ratio 10, root chord 115 mm, rounded tips, radius 2 mm, root thickness 11 %, cavitation 19 kn, straight trailing edge"]))
                {
                    Equal(0.082, d.RootElement.GetProperty("brief").GetProperty("targetAreaM2").GetDouble(), "M7 area");
                    if (d.RootElement.GetProperty("candidates")[0].GetProperty("planformOutline").GetInt32() != ShearedEllipseId)
                        throw new Exception("M7 expected ShearedEllipse");
                    var n = d.RootElement.GetProperty("promptNumbers").EnumerateArray().ToArray();
                    Notice(n, "aspect ratio 10", true, "--prompt", "used in the wing size");
                    Notice(n, "root chord 115 mm", true, "--prompt", "used in the wing size");
                    Notice(n, "radius 2 mm", true, "--prompt", "used in the corners of the tip");
                    Notice(n, "root thickness 11 %", false, null, "not used:");
                    Notice(n, "cavitation 19 kn", false, null, "not used:");
                    Notice(n, "straight trailing edge", true, "--prompt", "used as outline:", "Sheared Ellipse Carve");
                }

                // 8. Refused ellipse ("No ellipse.") + numbers
                using (var d = await PromptJson("strategize", ["--discipline", "surf", "--prompt", "90 kg rider, 10 to 18 kn, area 800 cm2, span at most 900 mm. No ellipse."]))
                {
                    Equal(0.9, d.RootElement.GetProperty("brief").GetProperty("maxSpanM").GetDouble(), "M8 span");
                    if (d.RootElement.GetProperty("candidates").EnumerateArray().Any(c => c.GetProperty("planformOutline").GetInt32() == ShearedEllipseId))
                        throw new Exception("M8 refused ellipse must not produce ShearedEllipse");
                    var n = d.RootElement.GetProperty("promptNumbers").EnumerateArray().ToArray();
                    if (n.Any(x => x.GetProperty("message").GetString()!.Contains("used as outline", StringComparison.OrdinalIgnoreCase)))
                        throw new Exception("M8 refused ellipse must not emit outline receipt");
                }

                // 9. Elliptical lift distribution (not outline) + numbers
                using (var d = await PromptJson("strategize", ["--discipline", "surf", "--prompt", "85 kg rider, 10 to 18 kn, area 800 cm2, elliptical lift distribution"]))
                {
                    Equal(85 * G, d.RootElement.GetProperty("brief").GetProperty("loadN").GetDouble(), "M9 load");
                    if (d.RootElement.GetProperty("candidates").EnumerateArray().Any(c => c.GetProperty("planformOutline").GetInt32() == ShearedEllipseId))
                        throw new Exception("M9 elliptical lift distribution must not produce ShearedEllipse");
                    var n = d.RootElement.GetProperty("promptNumbers").EnumerateArray().ToArray();
                    if (n.Any(x => x.GetProperty("message").GetString()!.Contains("used as outline", StringComparison.OrdinalIgnoreCase)))
                        throw new Exception("M9 must not emit outline receipt");
                }

                // 10. Product name ("called Gull 900") + numbers
                using (var d = await PromptJson("strategize", ["--discipline", "surf", "--prompt", "85 kg rider, 10 to 18 kn, area 800 cm2, my board is called Gull 900"]))
                {
                    Equal(0.08, d.RootElement.GetProperty("brief").GetProperty("targetAreaM2").GetDouble(), "M10 area");
                    if (d.RootElement.GetProperty("candidates").EnumerateArray().Any(c => c.GetProperty("archFamily").GetInt32() == CrestedGullId))
                        throw new Exception("M10 product name Gull 900 must not produce CrestedGull");
                    var n = d.RootElement.GetProperty("promptNumbers").EnumerateArray().ToArray();
                    if (n.Any(x => x.GetProperty("message").GetString()!.Contains("used as arch", StringComparison.OrdinalIgnoreCase)))
                        throw new Exception("M10 product name must not emit arch receipt");
                    Notice(n, "900", false, null, "not used:");
                }

                // 11. Quoted ellipse + quoted span beside real gull + real numbers
                using (var d = await PromptJson("strategize", ["--discipline", "surf", "--prompt", "85 kg rider, 10 to 18 kn, area 800 cm2, gull wing; \"an ellipse, span 700 mm\""]))
                {
                    Equal(0.08, d.RootElement.GetProperty("brief").GetProperty("targetAreaM2").GetDouble(), "M11 area");
                    if (d.RootElement.GetProperty("candidates").EnumerateArray().Any(c => c.GetProperty("planformOutline").GetInt32() == ShearedEllipseId))
                        throw new Exception("M11 quoted ellipse must not produce ShearedEllipse");
                    if (d.RootElement.GetProperty("candidates")[0].GetProperty("archFamily").GetInt32() != CrestedGullId)
                        throw new Exception("M11 expected CrestedGull");
                    var n = d.RootElement.GetProperty("promptNumbers").EnumerateArray().ToArray();
                    Notice(n, "gull wing", true, "--prompt", "used as arch:", "gull");
                    Notice(n, "700", false, null, "not used:", "quotation");
                }

                // 12. Saved brief + new prompt adding ellipse AND replacing area & water
                string savedBrief = Path.Combine(dir, "m12-brief.json");
                var bw12 = new StringWriter();
                if (await Cli.RunAsync(["wing", "brief", "--discipline", "surf", "--load-n", "850", "--speeds-kn", "10,14,18", "--area-cm2", "900", "--max-span-m", "0.95", "--out", savedBrief, "--json"], bw12) != 0)
                    throw new Exception("M12 brief: " + bw12);
                using (var d = await PromptJson("strategize", ["--brief", savedBrief, "--prompt", "area 800 cm2, fresh water at 20 C, an ellipse"]))
                {
                    var b = d.RootElement.GetProperty("brief");
                    Equal(850, b.GetProperty("loadN").GetDouble(), "M12 kept load");
                    Equal(0.08, b.GetProperty("targetAreaM2").GetDouble(), "M12 replaced area");
                    Equal(0.95, b.GetProperty("maxSpanM").GetDouble(), "M12 kept span");
                    Equal(0, b.GetProperty("water").GetProperty("salinityGPerKg").GetDouble(), "M12 replaced fresh");
                    Equal(20, b.GetProperty("water").GetProperty("temperatureC").GetDouble(), "M12 replaced temp");
                    if (d.RootElement.GetProperty("candidates")[0].GetProperty("planformOutline").GetInt32() != ShearedEllipseId)
                        throw new Exception("M12 expected ShearedEllipse");
                    var n = d.RootElement.GetProperty("promptNumbers").EnumerateArray().ToArray();
                    NoticeEnds(n, "area 800 cm2", true, "used as --area-cm2 800", "replaces 900 cm2 of the saved brief");
                    NoticeEnds(n, "fresh water", true, "used as --water fresh", "replaces salt water of the saved brief");
                    NoticeEnds(n, "20 C", true, "used as --water-temp 20", "replaces 15 C of the saved brief");
                    Notice(n, "ellipse", true, "--prompt", "used as outline:", "Sheared Ellipse Carve");
                }

                // 13. wing brief --prompt with shape + numbers -> wing goal-seek --brief matches direct typed to the byte
                string m13Brief = Path.Combine(dir, "m13-brief.json");
                const string m13Prompt = "surf, 88 kg rider, 19 C fresh water, 10 to 18 kn, area 780 cm2, span under 880 mm, rounded tips, gull wing, an ellipse";
                var bw13 = new StringWriter();
                if (await Cli.RunAsync(["wing", "brief", "--discipline", "surf", "--prompt", m13Prompt, "--out", m13Brief, "--json"], bw13) != 0)
                    throw new Exception("M13 brief: " + bw13);
                using (var bDoc = JsonDocument.Parse(bw13.ToString()))
                {
                    var n = bDoc.RootElement.GetProperty("promptNumbers").EnumerateArray().ToArray();
                    Notice(n, "88 kg rider", true, "--prompt", "used as --mass-kg 88");
                    Notice(n, "span under 880 mm", true, "--prompt", "used as --max-span-m 0.879");
                    // No wing is built here, so no receipt says that a wing used a shape.
                    Notice(n, "ellipse", true, "--prompt", "read as outline:", "sheared ellipse");
                    Notice(n, "gull wing", true, "--prompt", "read as arch:", "gull");
                    Notice(n, "rounded tips", true, "--prompt", "read for the corners of the tip");
                }
                string dirTyped = Path.Combine(dir, "m13-typed"), dirStored = Path.Combine(dir, "m13-stored");
                var wt = new StringWriter();
                var ws = new StringWriter();
                if (await Cli.RunAsync(["wing", "goal-seek", "--discipline", "surf", "--prompt", m13Prompt, "--out-dir", dirTyped], wt) != 0)
                    throw new Exception("M13 typed: " + wt);
                if (await Cli.RunAsync(["wing", "goal-seek", "--brief", m13Brief, "--out-dir", dirStored], ws) != 0)
                    throw new Exception("M13 stored: " + ws);
                byte[] typedBytes = await File.ReadAllBytesAsync(Path.Combine(dirTyped, "sheared-ellipse-carve.foil"));
                byte[] storedBytes = await File.ReadAllBytesAsync(Path.Combine(dirStored, "sheared-ellipse-carve.foil"));
                if (!typedBytes.AsSpan().SequenceEqual(storedBytes))
                    throw new Exception("M13 stored brief diverged from typed prompt");
                var m13Size = WingEstimates.From(storedBytes, "check", 0);
                var m13Arch = WingArch.Of(storedBytes);
                if (Math.Abs(m13Size.AreaSquareMeters * 1e4 - 780) >= 0.5 || !(m13Size.OverallSpanMeters < 0.88) || Math.Abs(m13Arch.CrestShare - 0.05) > 5e-4)
                    throw new Exception($"M13 size/arch wrong: {m13Size} {m13Arch}");

                // 14. Ellipse + moustache arch + kit + depth + cruise + taper + Fahrenheit water
                using (var d = await PromptJson("strategize", ["--discipline", "surf", "--prompt", "80 kg rider, 7 kg kit, depth 0.5 m, speeds 10 to 18 kn, cruise 14 kn, area 850 cm2, tip chord 25 % of root, water at 68 F, moustache arch, straight trailing edge"]))
                {
                    var b = d.RootElement.GetProperty("brief");
                    Equal(87 * G, b.GetProperty("loadN").GetDouble(), "M14 load");
                    Equal(0.5, b.GetProperty("depthM").GetDouble(), "M14 depth");
                    Equal(0.085, b.GetProperty("targetAreaM2").GetDouble(), "M14 area");
                    Equal(0.25, b.GetProperty("estimatedTaper").GetDouble(), "M14 taper");
                    Equal(20, b.GetProperty("water").GetProperty("temperatureC").GetDouble(), "M14 temp 68F->20C");
                    double[] sp = [.. b.GetProperty("operatingTargets").EnumerateArray().Select(p => p.GetProperty("speedKn").GetDouble())];
                    if (!sp.SequenceEqual([10.0, 14.0, 18.0])) throw new Exception("M14 speeds: " + string.Join(",", sp));
                    var c0 = d.RootElement.GetProperty("candidates")[0];
                    if (c0.GetProperty("planformOutline").GetInt32() != ShearedEllipseId || c0.GetProperty("archFamily").GetInt32() != CrestedGullId)
                        throw new Exception("M14 expected ShearedEllipse + CrestedGull");
                    var n = d.RootElement.GetProperty("promptNumbers").EnumerateArray().ToArray();
                    Notice(n, "80 kg rider", true, "--prompt", "used as --mass-kg 80");
                    Notice(n, "7 kg kit", true, "--prompt", "used as --kit-kg 7");
                    Notice(n, "depth 0.5 m", true, "--prompt", "used as --depth-m 0.5");
                    Notice(n, "cruise 14 kn", true, "--prompt", "used as --speeds-kn 14", "does not weigh it as cruise");
                    Notice(n, "tip chord 25 % of root", true, "--prompt", "used as --taper 0.25");
                    Notice(n, "68 F", true, "--prompt", "used as --water-temp 20");
                    Notice(n, "straight trailing edge", true, "--prompt", "used as outline:", "Sheared Ellipse Carve");
                    Notice(n, "moustache", true, "--prompt", "used as arch:", "gull");
                }
            }
            finally { if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true); }
        });

        await RunCheck("Cli_WingPrompt_P2_FlagWinsAndOutOfRange", async () =>
        {
            const string prompt = "rider 90 kg; kit 8 kg; foil speed 10 kn; foil speed 18 kn; depth 0.45 m; span 1000 mm; area 1100 cm2; tip chord 25 % of root; fresh water at 18 C";
            foreach (string verb in new[] { "strategize", "goal-seek" })
            {
                using var fromPrompt = await PromptJson(verb, ["--discipline", "downwind", "--prompt", prompt]);
                var b = fromPrompt.RootElement.GetProperty("brief");
                Equal(98 * 9.80665, b.GetProperty("loadN").GetDouble(), "prompt load");
                Equal(0.45, b.GetProperty("depthM").GetDouble(), "prompt depth");
                Equal(1.0, b.GetProperty("maxSpanM").GetDouble(), "prompt span");
                Equal(0.11, b.GetProperty("targetAreaM2").GetDouble(), "prompt area");
                Equal(0.25, b.GetProperty("estimatedTaper").GetDouble(), "prompt taper");
                Equal(18, b.GetProperty("water").GetProperty("temperatureC").GetDouble(), "prompt water temp");
                Equal(0, b.GetProperty("water").GetProperty("salinityGPerKg").GetDouble(), "prompt fresh water");
                double[] speeds = [.. b.GetProperty("operatingTargets").EnumerateArray().Select(p => p.GetProperty("speedKn").GetDouble())];
                if (!speeds.SequenceEqual([10.0, 18.0])) throw new Exception("Expected [10,18], got " + string.Join(",", speeds));
                var usedNums = fromPrompt.RootElement.GetProperty("promptNumbers").EnumerateArray().ToArray();
                Notice(usedNums, "rider 90 kg", true, "--prompt", "used as --mass-kg 90");
                Notice(usedNums, "kit 8 kg", true, "--prompt", "used as --kit-kg 8");
                Notice(usedNums, "foil speed 10 kn", true, "--prompt", "used as --speeds-kn 10");
                Notice(usedNums, "foil speed 18 kn", true, "--prompt", "used as --speeds-kn 18");
                Notice(usedNums, "depth 0.45 m", true, "--prompt", "used as --depth-m 0.45");
                Notice(usedNums, "span 1000 mm", true, "--prompt", "used as --max-span-m 1");
                Notice(usedNums, "area 1100 cm2", true, "--prompt", "used as --area-cm2 1100");
                if (verb == "strategize") Notice(usedNums, "tip chord 25 % of root", false, null, "read as --taper 0.25", "not held by any wing: ");
                else Notice(usedNums, "tip chord 25 % of root", true, "--prompt", "used as --taper 0.25");
                Notice(usedNums, "18 C", true, "--prompt", "used as --water-temp 18");
                Notice(usedNums, "fresh water", true, "--prompt", "used as --water fresh");

                string[] typed = ["--discipline", "downwind", "--mass-kg", "95", "--kit-kg", "10", "--speeds-kn", "11,15,19", "--depth-m", "0.6", "--max-span-m", "1.1", "--area-cm2", "1200", "--taper", "0.3", "--water", "salt", "--water-temp", "20", "--prompt", prompt];
                using var fromFlags = await PromptJson(verb, typed);
                var bf = fromFlags.RootElement.GetProperty("brief");
                Equal(105 * 9.80665, bf.GetProperty("loadN").GetDouble(), "flag load");
                Equal(0.6, bf.GetProperty("depthM").GetDouble(), "flag depth");
                Equal(1.1, bf.GetProperty("maxSpanM").GetDouble(), "flag span");
                Equal(0.12, bf.GetProperty("targetAreaM2").GetDouble(), "flag area");
                Equal(0.3, bf.GetProperty("estimatedTaper").GetDouble(), "flag taper");
                Equal(20, bf.GetProperty("water").GetProperty("temperatureC").GetDouble(), "flag water temp");
                Equal(DisciplinePresets.DefaultSaltWater15C.SalinityGPerKg, bf.GetProperty("water").GetProperty("salinityGPerKg").GetDouble(), "flag salt water");
                var blocked = fromFlags.RootElement.GetProperty("promptNumbers").EnumerateArray().ToArray();
                foreach (string flag in new[] { "--mass-kg", "--kit-kg", "--speeds-kn", "--depth-m", "--max-span-m", "--area-cm2", "--taper", "--water-temp", "--water" })
                    if (!blocked.Any(n => !n.GetProperty("used").GetBoolean() && n.GetProperty("source").GetString() == flag &&
                        n.GetProperty("message").GetString() == $"not used: your {flag} counts"))
                        throw new Exception($"Missing 'not used: your {flag} counts' in {fromFlags.RootElement.GetProperty("promptNumbers")}");

                using var loadWins = await PromptJson(verb, ["--discipline", "downwind", "--load-n", "1050", "--speeds-kn", "10,14,18", "--prompt", "rider 90 kg; kit 8 kg"]);
                var loadNums = loadWins.RootElement.GetProperty("promptNumbers").EnumerateArray().ToArray();
                Notice(loadNums, "rider 90 kg", false, "--load-n", "not used: your --load-n counts");
                Notice(loadNums, "kit 8 kg", false, "--load-n", "not used: your --load-n counts");

                using var areaOor = await PromptJson(verb, ["--discipline", "downwind", "--speeds-kn", "10,14,18", "--area-cm2", "1100", "--prompt", "area 99999 cm2"]);
                Equal(0.11, areaOor.RootElement.GetProperty("brief").GetProperty("targetAreaM2").GetDouble(), "flag beats out-of-range area");
                Notice(areaOor.RootElement.GetProperty("promptNumbers").EnumerateArray().ToArray(), "area 99999 cm2", false, "--area-cm2", "not used: your --area-cm2 counts");

                using var tempOor = await PromptJson(verb, ["--discipline", "downwind", "--speeds-kn", "10,14,18", "--water-temp", "20", "--prompt", "fresh water at 51 C"]);
                Equal(20, tempOor.RootElement.GetProperty("brief").GetProperty("water").GetProperty("temperatureC").GetDouble(), "flag beats out-of-range temp");
                Equal(0, tempOor.RootElement.GetProperty("brief").GetProperty("water").GetProperty("salinityGPerKg").GetDouble(), "fresh water still applied");
                Notice(tempOor.RootElement.GetProperty("promptNumbers").EnumerateArray().ToArray(), "51 C", false, "--water-temp", "not used: your --water-temp counts");

                var human = new StringWriter();
                int hexit = await Cli.RunAsync(["wing", verb, "--discipline", "downwind", "--prompt", prompt, "--candidates", "2", "--seed", "42"], human);
                if (hexit != 0 || !human.ToString().Contains("used as --max-span-m 1", StringComparison.Ordinal))
                    throw new Exception("Human receipt missing: " + human);
                var lint = Lab01CopyLint.CheckText(human.ToString());
                if (!lint.Passed) throw new Exception("LAB-01 violation in prompt receipt: " + lint.Violations[0].Snippet);
            }
        });

        await RunCheck("Cli_WingPrompt_P3_RefusalNamesPromptWords", async () =>
        {
            foreach (var (verb, extra, prompt, expectedCode, expectedWords) in new (string, string[], string, string, string)[]
            {
                ("strategize", ["--discipline", "downwind", "--speeds-kn", "10,14,18"], "area 99999 cm2", "WING-BRIEF-INVALID", "area 99999 cm2"),
                ("goal-seek", ["--discipline", "downwind", "--speeds-kn", "10,14,18"], "area 99999 cm2", "WING-BRIEF-INVALID", "area 99999 cm2"),
                ("strategize", ["--discipline", "downwind", "--speeds-kn", "10,14,18"], "water at 51 C", "WING-BRIEF-INVALID", "water at 51 C"),
                ("goal-seek", ["--discipline", "downwind", "--speeds-kn", "10,14,18"], "water at 51 C", "WING-BRIEF-INVALID", "water at 51 C"),
                ("strategize", ["--discipline", "downwind", "--speeds-kn", "10,14,18"], "span 9 m", "WING-BRIEF-INVALID", "span 9 m"),
                ("strategize", ["--discipline", "downwind", "--speeds-kn", "10,14,18"], "rider 600 kg", "WING-BRIEF-INVALID", "rider 600 kg"),
                ("goal-seek", ["--discipline", "downwind"], "top 22 kn", "WING-GOALSEEK-MULTIPOINT-REQUIRED", "top 22 kn")
            })
            {
                var w = new StringWriter();
                int exit = await Cli.RunAsync(["wing", verb, .. extra, "--prompt", prompt, "--candidates", "2", "--seed", "42", "--json"], w);
                if (exit != 2) throw new Exception($"{verb} '{prompt}': expected exit 2, got {exit}: {w}");
                using var err = JsonDocument.Parse(w.ToString());
                if (err.RootElement.GetProperty("code").GetString() != expectedCode ||
                    !err.RootElement.GetProperty("reason").GetString()!.Contains(expectedWords, StringComparison.OrdinalIgnoreCase))
                    throw new Exception($"{verb} '{prompt}': expected {expectedCode} naming '{expectedWords}', got {w}");
            }
        });

        await RunCheck("Cli_WingPrompt_P4_BriefReplacementReceipts", async () =>
        {
            string dir = TestTemp.NewDirectory("wing-p4-");
            try
            {
                string briefPath = Path.Combine(dir, "brief.json"), stratPath = Path.Combine(dir, "strategy.json");
                var w = new StringWriter();
                int exit = await Cli.RunAsync(["wing", "brief", "--discipline", "downwind", "--load-n", "1050", "--speeds-kn", "10,14,18", "--max-span-m", "0.9", "--area-cm2", "1060", "--depth-m", "0.45", "--taper", "0.35", "--out", briefPath, "--json"], w);
                if (exit != 0) throw new Exception("brief: " + w);

                const string prompt = "span at most 1000 mm; area 1100 cm2; speeds 11,15,19 kn; fresh water at 22 C; rider 90 kg; depth 0.55 m; tip chord 25 % of root";
                foreach (string verb in new[] { "strategize", "goal-seek" })
                {
                    using var doc = await PromptJson(verb, ["--brief", briefPath, "--prompt", prompt, .. (verb == "strategize" ? ["--out", stratPath] : Array.Empty<string>())]);
                    var b = doc.RootElement.GetProperty("brief");
                    Equal(1.0, b.GetProperty("maxSpanM").GetDouble(), "replaced span");
                    Equal(0.11, b.GetProperty("targetAreaM2").GetDouble(), "replaced area");
                    Equal(90 * 9.80665, b.GetProperty("loadN").GetDouble(), "replaced load");
                    Equal(0.55, b.GetProperty("depthM").GetDouble(), "replaced depth");
                    Equal(0.25, b.GetProperty("estimatedTaper").GetDouble(), "replaced taper");
                    Equal(22, b.GetProperty("water").GetProperty("temperatureC").GetDouble(), "replaced water temp");
                    Equal(0, b.GetProperty("water").GetProperty("salinityGPerKg").GetDouble(), "replaced water salinity");
                    double[] speeds = [.. b.GetProperty("operatingTargets").EnumerateArray().Select(p => p.GetProperty("speedKn").GetDouble())];
                    if (!speeds.SequenceEqual([11.0, 15.0, 19.0])) throw new Exception("Replaced speeds: " + string.Join(",", speeds));
                    var nums = doc.RootElement.GetProperty("promptNumbers").EnumerateArray().ToArray();
                    NoticeEnds(nums, "span at most 1000 mm", true, "used as --max-span-m 1", "replaces 0.9 m of the saved brief");
                    NoticeEnds(nums, "area 1100 cm2", true, "used as --area-cm2 1100", "replaces 1060 cm2 of the saved brief");
                    NoticeEnds(nums, "speeds 11,15,19 kn", true, "used as --speeds-kn 11,15,19", "replaces 10,14,18 kn of the saved brief");
                    NoticeEnds(nums, "22 C", true, "used as --water-temp 22", "replaces 15 C of the saved brief");
                    NoticeEnds(nums, "fresh water", true, "used as --water fresh", "replaces salt water of the saved brief");
                    NoticeEnds(nums, "rider 90 kg", true, "used as --mass-kg 90", "replaces 1050 N of the saved brief");
                    NoticeEnds(nums, "depth 0.55 m", true, "used as --depth-m 0.55", "replaces 0.45 m of the saved brief");
                    // Both wings of strategize have a wider tip than 25 %. goal-seek refuses both wings for their speeds, so none is judged.
                    if (verb == "strategize") Notice(nums, "tip chord 25 % of root", false, null, "read as --taper 0.25", "replaces 0.35 of the saved brief; not held by any wing: ");
                    else NoticeEnds(nums, "tip chord 25 % of root", true, "used as --taper 0.25", "replaces 0.35 of the saved brief");
                }

                using var fromStrat = await PromptJson("goal-seek", ["--strategy", stratPath, "--prompt", "rider 92 kg"]);
                Equal(92 * 9.80665, fromStrat.RootElement.GetProperty("brief").GetProperty("loadN").GetDouble(), "replaced strategy load");
                NoticeEnds(fromStrat.RootElement.GetProperty("promptNumbers").EnumerateArray().ToArray(), "rider 92 kg", true, "used as --mass-kg 92", "of the saved brief");
            }
            finally { if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true); }
        });

        await RunCheck("Cli_WingPrompt_P5_NoFlagFieldsNamedNotUsed", async () =>
        {
            const string prompt = "root thickness 11 %; cavitation 19 kn; depth at least 0.5 m; wind 22 kn; mast 80 cm; kit 8 kg; \"span 800 mm\"";
            foreach (string verb in new[] { "strategize", "goal-seek" })
            {
                using var doc = await PromptJson(verb, ["--discipline", "downwind", "--speeds-kn", "10,14,18", "--prompt", prompt]);
                var b = doc.RootElement.GetProperty("brief");
                if (b.TryGetProperty("targetRootThicknessPercent", out var tc) && tc.ValueKind != JsonValueKind.Null)
                    throw new Exception("Root thickness bypassed the table: " + tc);
                var nums = doc.RootElement.GetProperty("promptNumbers").EnumerateArray().ToArray();
                if (nums.Any(n => n.GetProperty("used").GetBoolean()))
                    throw new Exception("An unsupported field was marked used: " + doc.RootElement.GetProperty("promptNumbers"));
                foreach (string w in new[] { "root thickness 11 %", "cavitation 19 kn", "depth at least 0.5 m", "wind 22 kn", "mast 80 cm", "kit 8 kg", "800" })
                    Notice(nums, w, false, null, "not used:");
            }

            using var waterOwner = await PromptJson("strategize", ["--discipline", "downwind", "--speeds-kn", "10,14,18", "--prompt", "20 C air, 16 C fresh water"]);
            Equal(16, waterOwner.RootElement.GetProperty("brief").GetProperty("water").GetProperty("temperatureC").GetDouble(), "water owned 16 C");
            var wn = waterOwner.RootElement.GetProperty("promptNumbers").EnumerateArray().ToArray();
            Notice(wn, "20 C", false, null, "not used:");
            Notice(wn, "16 C", true, "--prompt", "used as --water-temp 16");

            using var contra = await PromptJson("strategize", ["--discipline", "downwind", "--speeds-kn", "10,14,18", "--prompt", "rider 90 kg; rider 95 kg; span 900 mm; span 1000 mm"]);
            var cn = contra.RootElement.GetProperty("promptNumbers").EnumerateArray().ToArray();
            if (cn.Length != 4 || cn.Any(n => n.GetProperty("used").GetBoolean()))
                throw new Exception("Contradictions not refused: " + contra.RootElement.GetProperty("promptNumbers"));
        });

        await RunCheck("Cli_WingPrompt_P6_OneReceiptPerRangeReading", async () =>
        {
            const string ranges = "span 900 to 1100 mm; area 900 cm 2 to 1200 cm 2; tip chord 20 to 30 % of root";
            using var doc = await PromptJson("strategize", ["--discipline", "downwind", "--speeds-kn", "10,14,18", "--prompt", ranges]);
            var nums = doc.RootElement.GetProperty("promptNumbers").EnumerateArray().ToArray();
            if (nums.Length != 3) throw new Exception("Expected 3 reading receipts: " + doc.RootElement.GetProperty("promptNumbers"));
            Notice(nums, "span 900 to 1100 mm", true, "--prompt", "used as --max-span-m 1.1");
            Notice(nums, "area 900 cm 2 to 1200 cm 2", true, "--prompt", "used as --area-cm2 1050");
            Notice(nums, "tip chord 20 to 30 % of root", true, "--prompt", "used as --taper 0.25");
            var human = new StringWriter();
            if (await Cli.RunAsync(["wing", "strategize", "--discipline", "downwind", "--speeds-kn", "10,14,18", "--prompt", ranges, "--candidates", "2", "--seed", "42"], human) != 0)
                throw new Exception("human ranges failed: " + human);
            if (!human.ToString().Contains("Stated \"area 900 cm 2 to 1200 cm 2\": used as --area-cm2 1050", StringComparison.Ordinal))
                throw new Exception("Expected one human receipt for area range: " + human);

            using var spd = await PromptJson("strategize", ["--discipline", "downwind", "--prompt", "speeds 10 to 20 kn"]);
            var snums = spd.RootElement.GetProperty("promptNumbers").EnumerateArray().ToArray();
            if (snums.Length != 1) throw new Exception("Expected 1 speed-range receipt: " + spd.RootElement.GetProperty("promptNumbers"));
            if (snums[0].GetProperty("words").GetString() != "speeds 10 to 20 kn")
                throw new Exception("Expected full reading words, got: " + snums[0]);
            Notice(snums, "speeds 10 to 20 kn", true, "--prompt", "used as --speeds-kn 10,20");
            double[] sp = [.. spd.RootElement.GetProperty("brief").GetProperty("operatingTargets").EnumerateArray().Select(p => p.GetProperty("speedKn").GetDouble())];
            if (!sp.SequenceEqual([10.0, 20.0])) throw new Exception("Speed range targets: " + string.Join(",", sp));

            using var spdBlocked = await PromptJson("strategize", ["--discipline", "downwind", "--speeds-kn", "11,15,19", "--prompt", "speeds 10 to 20 kn"]);
            var sb = spdBlocked.RootElement.GetProperty("promptNumbers").EnumerateArray().ToArray();
            if (sb.Length != 1) throw new Exception("Expected 1 blocked speed-range receipt: " + spdBlocked.RootElement.GetProperty("promptNumbers"));
            Notice(sb, "speeds 10 to 20 kn", false, "--speeds-kn", "not used: your --speeds-kn counts");

            using var oorRange = await PromptJson("strategize", ["--discipline", "downwind", "--speeds-kn", "10,14,18", "--area-cm2", "1100", "--prompt", "area 99999 to 100000 cm2"]);
            var orNums = oorRange.RootElement.GetProperty("promptNumbers").EnumerateArray().ToArray();
            if (orNums.Length != 1) throw new Exception("Expected 1 out-of-range area-range receipt: " + oorRange.RootElement.GetProperty("promptNumbers"));
            Notice(orNums, "area 99999 to 100000 cm2", false, "--area-cm2", "not used: your --area-cm2 counts");
        });

        await RunCheck("Cli_WingPrompt_P7_CruiseAndSpanCeilingParity", async () =>
        {
            using var cruise = await PromptJson("strategize", ["--discipline", "downwind", "--prompt", "speeds 10 to 20 kn; cruise 14 kn"]);
            double[] sp = [.. cruise.RootElement.GetProperty("brief").GetProperty("operatingTargets").EnumerateArray().Select(p => p.GetProperty("speedKn").GetDouble())];
            if (!sp.SequenceEqual([10.0, 14.0, 20.0])) throw new Exception("Cruise speed missing: " + string.Join(",", sp));
            var cnums = cruise.RootElement.GetProperty("promptNumbers").EnumerateArray().ToArray();
            Notice(cnums, "cruise 14 kn", true, "--prompt", "used as --speeds-kn 14", "does not weigh it as cruise");

            foreach (string verb in new[] { "strategize", "goal-seek" })
            {
                using var byFlag = await PromptJson(verb, ["--discipline", "downwind", "--speeds-kn", "10,14,18", "--max-span-m", "1"]);
                using var byPrompt = await PromptJson(verb, ["--discipline", "downwind", "--speeds-kn", "10,14,18", "--prompt", "span at most 1000 mm"]);
                Equal(byFlag.RootElement.GetProperty("brief").GetProperty("maxSpanM").GetDouble(),
                    byPrompt.RootElement.GetProperty("brief").GetProperty("maxSpanM").GetDouble(), $"{verb} maxSpanM parity");
                var fc = byFlag.RootElement.GetProperty("candidates").EnumerateArray().Select(c => c.GetProperty("sourceBlake3").GetString()).ToArray();
                var pc = byPrompt.RootElement.GetProperty("candidates").EnumerateArray().Select(c => c.GetProperty("sourceBlake3").GetString()).ToArray();
                if (!fc.SequenceEqual(pc))
                    throw new Exception($"{verb} span ceiling diverged from --max-span-m (RecipeSize 1 mm inset leak): {string.Join(",", fc)} vs {string.Join(",", pc)}");
            }
        });

        await RunCheck("Cli_WingPrompt_P8_OtherNumbersNeverOfferedAsTemperature", async () =>
        {
            foreach (string prompt in new[]
            {
                "speeds 12,16,20 kn; fresh water 22 C",
                "speeds 12, 16, 20 kn; fresh water 22 C",
                "speeds 12, 16 and 20 kn; fresh water 22 C",
                "aspect ratio 9; fresh water 22 C"
            })
            {
                foreach (string verb in new[] { "strategize", "goal-seek" })
                {
                    string[] extra = prompt.StartsWith("aspect", StringComparison.Ordinal) ? ["--speeds-kn", "10,14,18"] : [];
                    using var doc = await PromptJson(verb, ["--discipline", "downwind", .. extra, "--prompt", prompt]);
                    Equal(22, doc.RootElement.GetProperty("brief").GetProperty("water").GetProperty("temperatureC").GetDouble(), prompt);
                    Equal(0, doc.RootElement.GetProperty("brief").GetProperty("water").GetProperty("salinityGPerKg").GetDouble(), prompt);
                    var nums = doc.RootElement.GetProperty("promptNumbers").EnumerateArray().ToArray();
                    if (nums.Length != 3) throw new Exception($"{prompt}: expected 3 receipts, got {doc.RootElement.GetProperty("promptNumbers")}");
                    if (nums.Any(n => !n.GetProperty("words").GetString()!.Contains("22", StringComparison.Ordinal) &&
                        n.GetProperty("message").GetString()!.Contains("temperature", StringComparison.OrdinalIgnoreCase)))
                        throw new Exception($"{prompt}: non-temperature offered as temperature: {doc.RootElement.GetProperty("promptNumbers")}");

                    var human = new StringWriter();
                    int exit = await Cli.RunAsync(["wing", verb, "--discipline", "downwind", .. extra, "--prompt", prompt, "--candidates", "2", "--seed", "42"], human);
                    if (exit != 0 || human.ToString().Contains("Possible temperature", StringComparison.Ordinal) ||
                        human.ToString().Contains("temperature is not owned", StringComparison.Ordinal))
                        throw new Exception($"{prompt} human leaked temperature notice: {human}");
                }
            }
        });

        await RunCheck("Cli_WingPrompt_P9_BaselineNoPromptAndErrorsMatch", async () =>
        {
            string storeDir = TestTemp.NewDirectory("wing-p9-store-");
            try
            {
                static string NormWall(string s) => Regex.Replace(s.Replace("\r\n", "\n"), @"(""wallMs"":\s*)[0-9]+(?:\.[0-9]+)?(?:[eE][+-]?[0-9]+)?", "${1}0");
                async Task<(int Exit, string Out)> RunCli(params string[] cliArgs)
                {
                    var w = new StringWriter { NewLine = "\n" };
                    return (await Cli.RunAsync(cliArgs, w), w.ToString().Replace("\r\n", "\n"));
                }

                var (u1Exit, u1) = await RunCli("wing");
                var (u2Exit, u2) = await RunCli("wing", "--help");
                if (u1Exit != 2 || u2Exit != 2 || u1 != u2 || !u1.Contains("[--prompt <text>]", StringComparison.Ordinal) || !u1.Contains("--byok --prompt <text>", StringComparison.Ordinal))
                    throw new Exception($"usage mismatch: exit {u1Exit}/{u2Exit}");

                foreach (string verb in new[] { "strategize", "goal-seek" })
                {
                    string[] baseArgs = verb == "strategize"
                        ? ["wing", "strategize", "--discipline", "downwind", "--load-n", "1050", "--speeds-kn", "10,14,18", "--candidates", "2", "--seed", "42"]
                        : ["wing", "goal-seek", "--discipline", "downwind", "--load-n", "1050", "--speeds-kn", "10,14,18", "--candidates", "2", "--max-evals", "4", "--seed", "42"];
                    var (h0Exit, h0) = await RunCli(baseArgs);
                    var (hWExit, hW) = await RunCli([.. baseArgs, "--prompt", "easy and stable"]);
                    var (j0Exit, j0) = await RunCli([.. baseArgs, "--json"]);
                    var (jEExit, jE) = await RunCli([.. baseArgs, "--prompt", "", "--json"]);
                    var (jWExit, jW) = await RunCli([.. baseArgs, "--prompt", "easy and stable", "--json"]);
                    if (h0Exit != 0 || hWExit != 0 || j0Exit != 0 || jEExit != 0 || jWExit != 0)
                        throw new Exception($"{verb} non-zero exit: {h0Exit}/{hWExit}/{j0Exit}/{jEExit}/{jWExit}");
                    if ((verb == "strategize" && h0 != hW) || hW.Contains("Stated \"", StringComparison.Ordinal))
                        throw new Exception($"{verb} words-only prompt changed human output or leaked receipt");
                    if (NormWall(j0) != NormWall(jE))
                        throw new Exception($"{verb} empty prompt diverged from no-prompt JSON");
                    using var dw = JsonDocument.Parse(jW);
                    if (dw.RootElement.TryGetProperty("promptNumbers", out _))
                        throw new Exception($"{verb} words-only prompt emitted promptNumbers");
                }

                var (bpHExit, bpH) = await RunCli("wing", "strategize", "--discipline", "downwind", "--load-n", "1050", "--speeds-kn", "10,14,18", "--byok", "--prompt", "Downwind glide wing", "--store", storeDir);
                var (bpJExit, bpJ) = await RunCli("wing", "strategize", "--discipline", "downwind", "--load-n", "1050", "--speeds-kn", "10,14,18", "--byok", "--prompt", "Downwind glide wing", "--store", storeDir, "--json");
                if (bpHExit != 0 || bpJExit != 0 || bpH.Contains("Stated \"", StringComparison.Ordinal) || bpJ.Contains("promptNumbers", StringComparison.Ordinal))
                    throw new Exception($"BYOK words-only preview leaked receipt: {bpHExit}/{bpJExit}");

                foreach (var (code, errArgs) in new (string, string[])[]
                {
                    ("WING-BYOK-INVALID", ["wing", "strategize", "--discipline", "downwind", "--load-n", "1050", "--speeds-kn", "10,14,18", "--byok", "--json"]),
                    ("WING-BRIEF-INVALID", ["wing", "strategize", "--discipline", "downwind", "--load-n", "1050", "--mass-kg", "90", "--speeds-kn", "10,14,18", "--byok", "--prompt", "easy and stable", "--json"]),
                    ("WING-BRIEF-INVALID", ["wing", "strategize", "--discipline", "downwind", "--load-n", "1050", "--speeds-kn", "", "--byok", "--prompt", "easy and stable", "--json"]),
                    ("WING-BRIEF-INVALID", ["wing", "strategize", "--discipline", "downwind", "--load-n", "1050", "--mass-kg", "90", "--speeds-kn", "10,14,18", "--prompt", "easy and stable", "--json"]),
                    ("WING-BRIEF-INVALID", ["wing", "strategize", "--discipline", "downwind", "--load-n", "1050", "--speeds-kn", "", "--prompt", "easy and stable", "--json"]),
                    ("WING-BRIEF-INVALID", ["wing", "strategize", "--speeds-kn", "10,14,18", "--json"]),
                    ("WING-BRIEF-INVALID", ["wing", "strategize", "--brief", "missing.json", "--load-n", "1050", "--json"])
                })
                {
                    var (eExit, eOut) = await RunCli(errArgs);
                    using var ed = JsonDocument.Parse(eOut);
                    if (eExit != 2 || ed.RootElement.GetProperty("code").GetString() != code)
                        throw new Exception($"Expected exit 2 {code}, got {eExit}: {eOut}");
                }
            }
            finally { if (Directory.Exists(storeDir)) Directory.Delete(storeDir, recursive: true); }
        });

        await RunCheck("Cli_WingPrompt_P10_WaterKindAndSalinityPrecedence", async () =>
        {
            double saltSal = DisciplinePresets.DefaultSaltWater15C.SalinityGPerKg;
            (string Prompt, string? UntypedKind, string[] Words)[] kindTable =
            [
                ("fresh water", "fresh", ["fresh water"]),
                ("salt water", "salt", ["salt water"]),
                ("brackish water", null, ["brackish water"]),
                ("brackish", null, ["brackish"]),
                ("river", "fresh", ["river"]),
                ("fresh river", "fresh", ["river"]),
                ("lake", "fresh", ["lake"]),
                ("sea", "salt", ["sea"]),
                ("fresh river; salt water", null, ["river", "salt water"]),
                ("lake; sea", null, ["lake", "sea"]),
                ("fresh water; salt water", null, ["fresh water", "salt water"]),
                ("river; brackish water", null, ["river", "brackish water"])
            ];
            foreach (var row in kindTable)
            {
                if (row.UntypedKind is { } want)
                {
                    using var doc = await PromptJson("strategize", ["--discipline", "downwind", "--speeds-kn", "10,14,18", "--prompt", row.Prompt]);
                    Equal(want == "fresh" ? 0 : saltSal, doc.RootElement.GetProperty("brief").GetProperty("water").GetProperty("salinityGPerKg").GetDouble(), $"untyped '{row.Prompt}'");
                    var nums = doc.RootElement.GetProperty("promptNumbers").EnumerateArray().ToArray();
                    if (nums.Length != 1) throw new Exception($"untyped '{row.Prompt}': expected 1 receipt, got {doc.RootElement.GetProperty("promptNumbers")}");
                    Notice(nums, row.Words[0], true, "--prompt", $"used as --water {want}");
                }
                else
                {
                    var errW = new StringWriter();
                    int errExit = await Cli.RunAsync(["wing", "strategize", "--discipline", "downwind", "--speeds-kn", "10,14,18", "--prompt", row.Prompt, "--candidates", "2", "--seed", "42", "--json"], errW);
                    if (errExit != 2 || !errW.ToString().Contains("WING-BRIEF-INVALID", StringComparison.Ordinal))
                        throw new Exception($"untyped '{row.Prompt}' must refuse: exit {errExit} {errW}");
                }
                foreach (string typedKind in new[] { "salt", "fresh" })
                {
                    using var doc = await PromptJson("strategize", ["--discipline", "downwind", "--speeds-kn", "10,14,18", "--water", typedKind, "--prompt", row.Prompt]);
                    Equal(typedKind == "fresh" ? 0 : saltSal, doc.RootElement.GetProperty("brief").GetProperty("water").GetProperty("salinityGPerKg").GetDouble(), $"--water {typedKind} '{row.Prompt}'");
                    var nums = doc.RootElement.GetProperty("promptNumbers").EnumerateArray().ToArray();
                    if (nums.Length != row.Words.Length)
                        throw new Exception($"--water {typedKind} '{row.Prompt}': expected {row.Words.Length} receipts, got {doc.RootElement.GetProperty("promptNumbers")}");
                    foreach (string word in row.Words)
                        Notice(nums, word, false, "--water", "not used: your --water counts");
                }
            }

            foreach (string verb in new[] { "strategize", "goal-seek" })
            {
                using var riverConflict = await PromptJson(verb, ["--discipline", "downwind", "--speeds-kn", "10,14,18", "--water", "salt", "--prompt", "fresh river at 18 C; salt water"]);
                var cw = riverConflict.RootElement.GetProperty("brief").GetProperty("water");
                Equal(18, cw.GetProperty("temperatureC").GetDouble(), "water temp kept beside --water salt");
                Equal(saltSal, cw.GetProperty("salinityGPerKg").GetDouble(), "--water salt wins over fresh river; salt water");
                var cn = riverConflict.RootElement.GetProperty("promptNumbers").EnumerateArray().ToArray();
                Notice(cn, "18 C", true, "--prompt", "used as --water-temp 18");
                Notice(cn, "river", false, "--water", "not used: your --water counts");
                Notice(cn, "salt water", false, "--water", "not used: your --water counts");

                using var brackishTemp = await PromptJson(verb, ["--discipline", "downwind", "--speeds-kn", "10,14,18", "--water", "fresh", "--prompt", "brackish water at 18 C"]);
                Equal(18, brackishTemp.RootElement.GetProperty("brief").GetProperty("water").GetProperty("temperatureC").GetDouble(), "brackish temp kept");
                Equal(0, brackishTemp.RootElement.GetProperty("brief").GetProperty("water").GetProperty("salinityGPerKg").GetDouble(), "--water fresh beats brackish");
                var bn = brackishTemp.RootElement.GetProperty("promptNumbers").EnumerateArray().ToArray();
                Notice(bn, "brackish water", false, "--water", "not used: your --water counts");
                Notice(bn, "18 C", true, "--prompt", "used as --water-temp 18");

                using var tempConflict = await PromptJson(verb, ["--discipline", "downwind", "--speeds-kn", "10,14,18", "--water-temp", "20", "--prompt", "fresh water at 18 C; water at 22 C"]);
                Equal(20, tempConflict.RootElement.GetProperty("brief").GetProperty("water").GetProperty("temperatureC").GetDouble(), "--water-temp beats conflicting temps");
                Equal(0, tempConflict.RootElement.GetProperty("brief").GetProperty("water").GetProperty("salinityGPerKg").GetDouble(), "fresh water still applied beside --water-temp");
                var tn = tempConflict.RootElement.GetProperty("promptNumbers").EnumerateArray().ToArray();
                Notice(tn, "18 C", false, "--water-temp", "not used: your --water-temp counts");
                Notice(tn, "22 C", false, "--water-temp", "not used: your --water-temp counts");
                Notice(tn, "fresh water", true, "--prompt", "used as --water fresh");
            }

            foreach (var (tempPrompt, receiptWord) in new (string, string?)[]
            {
                ("water at 18 to 22 C", "18 to 22 C"),
                ("fresh water at 21", null),
                ("fresh water at 72 F", "72 F")
            })
            {
                using var td = await PromptJson("strategize", ["--discipline", "downwind", "--speeds-kn", "10,14,18", "--water-temp", "20", "--prompt", tempPrompt]);
                Equal(20, td.RootElement.GetProperty("brief").GetProperty("water").GetProperty("temperatureC").GetDouble(), $"--water-temp '{tempPrompt}'");
                if (receiptWord is not null)
                    Notice(td.RootElement.GetProperty("promptNumbers").EnumerateArray().ToArray(), receiptWord, false, "--water-temp", "not used: your --water-temp counts");
            }
            var assumedOut = new StringWriter();
            if (await Cli.RunAsync(["wing", "strategize", "--discipline", "downwind", "--speeds-kn", "10,14,18", "--water-temp", "20", "--prompt", "water 18", "--candidates", "2", "--seed", "42"], assumedOut) != 0)
                throw new Exception("--water-temp 'water 18' failed: " + assumedOut);
            if (assumedOut.ToString().Contains("as Celsius", StringComparison.OrdinalIgnoreCase))
                throw new Exception("--water-temp still ran assumed-Celsius rule: " + assumedOut);

            string dir = TestTemp.NewDirectory("wing-p10-");
            try
            {
                string briefPath = Path.Combine(dir, "brief.json");
                var bw = new StringWriter();
                if (await Cli.RunAsync(["wing", "brief", "--discipline", "downwind", "--load-n", "1050", "--speeds-kn", "10,14,18", "--out", briefPath, "--json"], bw) != 0)
                    throw new Exception("brief: " + bw);
                using var rep = await PromptJson("strategize", ["--brief", briefPath, "--prompt", "fresh water"]);
                Equal(0, rep.RootElement.GetProperty("brief").GetProperty("water").GetProperty("salinityGPerKg").GetDouble(), "saved brief water replaced without numbers");
                NoticeEnds(rep.RootElement.GetProperty("promptNumbers").EnumerateArray().ToArray(), "fresh water", true, "used as --water fresh", "replaces salt water of the saved brief");
            }
            finally { if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true); }
        });

        await RunCheck("Cli_WingPrompt_P11_ByokUnusedReceiptNamesAssistant", async () =>
        {
            string storeDir = TestTemp.NewDirectory("wing-p11-store-");
            try
            {
                const string prompt = "root thickness 11 %; aspect ratio 9; area 1100 cm2; fresh water at 18 C; salt water";
                string[] baseArgs = ["wing", "strategize", "--discipline", "downwind", "--load-n", "1050", "--speeds-kn", "10,14,18", "--area-cm2", "1200", "--water", "salt", "--byok", "--prompt", prompt, "--store", storeDir];

                var prevJson = new StringWriter();
                if (await Cli.RunAsync([.. baseArgs, "--json"], prevJson) != 0) throw new Exception("byok preview json: " + prevJson);
                using var prevDoc = JsonDocument.Parse(prevJson.ToString());
                Equal(18, prevDoc.RootElement.GetProperty("water").GetProperty("temperatureC").GetDouble(), "byok preview temp");
                Equal(DisciplinePresets.DefaultSaltWater15C.SalinityGPerKg, prevDoc.RootElement.GetProperty("water").GetProperty("salinityGPerKg").GetDouble(), "byok preview salt");
                var pnums = prevDoc.RootElement.GetProperty("promptNumbers").EnumerateArray().ToArray();
                Notice(pnums, "18 C", true, "--prompt", "used as --water-temp 18");
                Notice(pnums, "root thickness 11 %", false, null, "not used by this command; the assistant reads your words");
                Notice(pnums, "aspect ratio 9", false, "--area-cm2", "not used by this command; the assistant reads your words");
                Notice(pnums, "area 1100 cm2", false, "--area-cm2", "not used by this command; the assistant reads your words");
                Notice(pnums, "fresh water", false, "--water", "not used by this command; the assistant reads your words");
                Notice(pnums, "salt water", false, "--water", "not used by this command; the assistant reads your words");

                var prevHuman = new StringWriter();
                if (await Cli.RunAsync(baseArgs, prevHuman) != 0) throw new Exception("byok preview human: " + prevHuman);
                if (!prevHuman.ToString().Contains("not used by this command; the assistant reads your words", StringComparison.Ordinal))
                    throw new Exception("byok human missing assistant notice: " + prevHuman);
                var lint = Lab01CopyLint.CheckText(prevHuman.ToString());
                if (!lint.Passed) throw new Exception("LAB-01 violation in byok receipt: " + lint.Violations[0].Snippet);

                string sha = prevDoc.RootElement.GetProperty("payloadSha256").GetString()!;
                var runJson = new StringWriter();
                if (await Cli.RunAsync([.. baseArgs, "--candidates", "2", "--confirm-payload-sha256", sha, "--json"], runJson) != 0)
                    throw new Exception("byok run json: " + runJson);
                using var runDoc = JsonDocument.Parse(runJson.ToString());
                var rnums = runDoc.RootElement.GetProperty("promptNumbers").EnumerateArray().ToArray();
                Notice(rnums, "root thickness 11 %", false, null, "not used by this command; the assistant reads your words");
                Notice(rnums, "aspect ratio 9", false, "--area-cm2", "not used by this command; the assistant reads your words");
                Notice(rnums, "area 1100 cm2", false, "--area-cm2", "not used by this command; the assistant reads your words");
            }
            finally { if (Directory.Exists(storeDir)) Directory.Delete(storeDir, recursive: true); }
        });

        await RunCheck("Cli_WingPrompt_P12_WordRangeAndRoundTripExactness", async () =>
        {
            using var wordRange = await PromptJson("strategize", ["--discipline", "downwind", "--prompt", "speeds ten to twenty knots"]);
            var wn = wordRange.RootElement.GetProperty("promptNumbers").EnumerateArray().ToArray();
            if (wn.Length != 1) throw new Exception("Expected 1 receipt for word range: " + wordRange.RootElement.GetProperty("promptNumbers"));
            if (wn[0].GetProperty("words").GetString() != "speeds ten to twenty knots")
                throw new Exception($"Expected full reading 'speeds ten to twenty knots', got '{wn[0].GetProperty("words")}'");
            Notice(wn, "speeds ten to twenty knots", true, "--prompt", "used as --speeds-kn 10,20");

            using var exact = await PromptJson("strategize", ["--discipline", "downwind", "--prompt", "speeds 10.1234567 kn; speeds 18.1234567 kn; water at 72 F"]);
            double[] exSpeeds = [.. exact.RootElement.GetProperty("brief").GetProperty("operatingTargets").EnumerateArray().Select(p => p.GetProperty("speedKn").GetDouble())];
            if (exSpeeds.Length != 2 || exSpeeds[0] != 10.1234567 || exSpeeds[1] != 18.1234567)
                throw new Exception("Prompt speeds lost precision: " + string.Join(",", exSpeeds.Select(v => v.ToString("R"))));
            var en = exact.RootElement.GetProperty("promptNumbers").EnumerateArray().ToArray();
            Notice(en, "10.1234567", true, "--prompt", "used as --speeds-kn 10.1234567");
            Notice(en, "18.1234567", true, "--prompt", "used as --speeds-kn 18.1234567");
            Notice(en, "72 F", true, "--prompt", "used as --water-temp " + (200.0 / 9).ToString("R", System.Globalization.CultureInfo.InvariantCulture));

            string dir = TestTemp.NewDirectory("wing-p12-");
            try
            {
                string briefPath = Path.Combine(dir, "brief.json");
                var bw = new StringWriter();
                if (await Cli.RunAsync(["wing", "brief", "--discipline", "downwind", "--load-n", "1050", "--speeds-kn", "10.0000001,10.0000002,14.123456789", "--out", briefPath, "--json"], bw) != 0)
                    throw new Exception("brief: " + bw);
                using var kept = await PromptJson("strategize", ["--brief", briefPath, "--prompt", "rider 90 kg"]);
                double[] keptSpeeds = [.. kept.RootElement.GetProperty("brief").GetProperty("operatingTargets").EnumerateArray().Select(p => p.GetProperty("speedKn").GetDouble())];
                if (!keptSpeeds.SequenceEqual([10.0000001, 10.0000002, 14.123456789]))
                    throw new Exception("Saved brief speeds were rewritten: " + string.Join(",", keptSpeeds.Select(v => v.ToString("R"))));
            }
            finally { if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true); }
        });

        await RunCheck("Cli_WingPrompt_P13_UsageNamesOfflinePrompt", async () =>
        {
            var w = new StringWriter { NewLine = "\n" };
            int exit = await Cli.RunAsync(["wing", "--help"], w);
            if (exit != 2) throw new Exception($"Expected exit 2, got {exit}");
            string[] lines = w.ToString().Split('\n');
            string? stratOpts = lines.FirstOrDefault(l => l.Contains("--byok --prompt <text>", StringComparison.Ordinal));
            if (stratOpts is null || !stratOpts.Contains("[--prompt <text>]", StringComparison.Ordinal))
                throw new Exception("strategize help line does not name offline [--prompt <text>]: " + stratOpts);
        });

        await RunCheck("Cli_WingUsage_ReturnsExit2AndLab01Clean", async () =>
        {
            var outWriter = new StringWriter();
            int exit = await Cli.RunAsync(["wing"], outWriter);
            if (exit != 2) throw new Exception($"Expected exit 2, got {exit}");
            string text = outWriter.ToString();
            if (!text.Contains("brief", StringComparison.Ordinal) ||
                !text.Contains("strategize", StringComparison.Ordinal) ||
                !text.Contains("goal-seek", StringComparison.Ordinal) ||
                !text.Contains("explain", StringComparison.Ordinal))
                throw new Exception($"Usage missing subcommands: {text}");
            var lines = text.Split('\n', StringSplitOptions.RemoveEmptyEntries);
            if (lines.Length > 25) throw new Exception($"Usage exceeded 25 lines: {lines.Length}");
            var lint = Lab01CopyLint.CheckText(text);
            if (!lint.Passed) throw new Exception($"LAB-01 violation: {lint.Violations[0].Snippet}");
        });

        await RunCheck("Cli_WingBrief_Admitted19_5Kn_ExactIttcAndOutFile", async () =>
        {
            string dir = TestTemp.NewDirectory("wing-");
            try
            {
                string outFile = Path.Combine(dir, "brief.json");
                var outWriter = new StringWriter();
                int exit = await Cli.RunAsync([
                    "wing", "brief",
                    "--discipline", "downwind",
                    "--load-n", "1050",
                    "--speeds-kn", "9.5,14.0,19.5",
                    "--depth-m", "0.45",
                    "--max-span-m", "1.10",
                    "--area-cm2", "1060",
                    "--fuselage-mm", "640",
                    "--out", outFile,
                    "--json"
                ], outWriter);
                if (exit != 0) throw new Exception($"Expected exit 0, got {exit}: {outWriter}");
                using var doc = JsonDocument.Parse(outWriter.ToString());
                var root = doc.RootElement;
                if (root.GetProperty("schemaVersion").GetInt32() != 1) throw new Exception("schemaVersion != 1");
                if (root.GetProperty("artifactKind").GetString() != "wing-brief") throw new Exception("artifactKind != wing-brief");
                if (!root.GetProperty("insideAdmittedReBracket").GetBoolean()) throw new Exception("Expected insideAdmittedReBracket == true");
                if (root.GetProperty("operatingTargets").GetArrayLength() != 3) throw new Exception("Expected 3 operating targets");

                var t0 = root.GetProperty("operatingTargets")[0];
                if (!(Math.Abs(t0.GetProperty("dynamicPressurePa").GetDouble() - 12253.21) <= 1.0))
                    throw new Exception("Unexpected q at 9.5 kn: " + t0.GetProperty("dynamicPressurePa"));
                if (!File.Exists(outFile)) throw new Exception("Expected --out file to be written atomically");
                string fileJson = await File.ReadAllTextAsync(outFile, Encoding.UTF8);
                using var fileDoc = JsonDocument.Parse(fileJson);
                if (fileDoc.RootElement.GetProperty("briefBlake3").GetString() != root.GetProperty("briefBlake3").GetString())
                    throw new Exception("brief.json hash mismatch vs stdout");
            }
            finally
            {
                if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
            }
        });

        await RunCheck("Cli_WingBrief_22Kn_EmitsReAboveAdmittedMaxWarning", async () =>
        {
            var outWriter = new StringWriter();
            int exit = await Cli.RunAsync([
                "wing", "brief",
                "--discipline", "downwind",
                "--load-n", "1050",
                "--speeds-kn", "9.5,14.0,22.0",
                "--depth-m", "0.45",
                "--max-span-m", "1.10",
                "--area-cm2", "1060",
                "--fuselage-mm", "640",
                "--json"
            ], outWriter);
            if (exit != 0) throw new Exception($"Expected exit 0, got {exit}: {outWriter}");
            using var doc = JsonDocument.Parse(outWriter.ToString());
            var root = doc.RootElement;
            if (root.GetProperty("insideAdmittedReBracket").GetBoolean())
                throw new Exception("Expected insideAdmittedReBracket == false at 22.0 kn");
            bool hasWarn = root.GetProperty("warnings").EnumerateArray()
                .Any(w => w.GetProperty("code").GetString() == "ReAboveAdmittedMax");
            if (!hasWarn) throw new Exception("Expected ReAboveAdmittedMax warning");
        });

        await RunCheck("Cli_WingBrief_InvalidInputs_Exit2WithCode", async () =>
        {
            var outWriter = new StringWriter();
            int exit = await Cli.RunAsync([
                "wing", "brief", "--discipline", "downwind", "--load-n", "1050",
                "--speeds-kn", "18,12", "--depth-m", "0.45", "--json"
            ], outWriter);
            if (exit != 2 || !outWriter.ToString().Contains("WING-BRIEF-INVALID", StringComparison.Ordinal))
                throw new Exception($"Expected exit 2 WING-BRIEF-INVALID, got {exit}: {outWriter}");

            outWriter.GetStringBuilder().Clear();
            exit = await Cli.RunAsync([
                "wing", "brief", "--discipline", "downwind", "--load-n", "1050",
                "--speeds-kn", "9.5,14.0", "--depth-m", "0", "--json"
            ], outWriter);
            if (exit != 2 || !outWriter.ToString().Contains("WING-BRIEF-INVALID", StringComparison.Ordinal))
                throw new Exception($"Expected exit 2 WING-BRIEF-INVALID for depth=0, got {exit}: {outWriter}");
        });

        await RunCheck("Cli_WingBrief_HumanStdout_PassesLab01CopyLint", async () =>
        {
            var outWriter = new StringWriter();
            int exit = await Cli.RunAsync([
                "wing", "brief", "--discipline", "downwind", "--load-n", "1050",
                "--speeds-kn", "9.5,14.0,19.5", "--depth-m", "0.45", "--max-span-m", "1.10", "--area-cm2", "1060"
            ], outWriter);
            if (exit != 0) throw new Exception($"Expected exit 0, got {exit}: {outWriter}");
            string text = outWriter.ToString();
            var lint = Lab01CopyLint.CheckText(text);
            if (!lint.Passed) throw new Exception($"LAB-01 violation: {lint.Violations[0].Snippet}");
            if (!text.Contains("admitted bounds", StringComparison.OrdinalIgnoreCase))
                throw new Exception($"Expected 'admitted bounds' phrasing in stdout: {text}");
        });

        await RunCheck("Cli_WingIo_BoundedReadAndStrictJsonAndAtomicWrite", async () =>
        {
            string dir = TestTemp.NewDirectory("wing-");
            try
            {
                // 1. Missing file -> DOC-IO (exit 5)
                try
                {
                    await WingGoalSeekVerb.ReadBoundedJsonAsync(Path.Combine(dir, "missing.json"));
                    throw new Exception("Expected DOC-IO");
                }
                catch (ContractError ce) when (ce.Code == "DOC-IO" && Cli.ExitForCode(ce.Code) == 5) { }

                // 2. Oversized (> 4 MiB) -> DOC-IO (exit 5)
                string bigPath = Path.Combine(dir, "big.json");
                await File.WriteAllBytesAsync(bigPath, new byte[4_194_305]);
                try
                {
                    await WingGoalSeekVerb.ReadBoundedJsonAsync(bigPath);
                    throw new Exception("Expected DOC-IO on >4 MiB");
                }
                catch (ContractError ce) when (ce.Code == "DOC-IO" && Cli.ExitForCode(ce.Code) == 5) { }

                // 3. Duplicate key / trailing comma / MaxDepth > 16 -> WING-ARTIFACT-INVALID (exit 2)
                string dupPath = Path.Combine(dir, "dup.json");
                await File.WriteAllTextAsync(dupPath, "{\"a\":1,\"a\":2}", Encoding.UTF8);
                try
                {
                    await WingGoalSeekVerb.ReadBoundedJsonAsync(dupPath);
                    throw new Exception("Expected WING-ARTIFACT-INVALID on duplicate key");
                }
                catch (ContractError ce) when (ce.Code == "WING-ARTIFACT-INVALID" && Cli.ExitForCode(ce.Code) == 2) { }

                string deepPath = Path.Combine(dir, "deep.json");
                await File.WriteAllTextAsync(deepPath, new string('[', 20) + "1" + new string(']', 20), Encoding.UTF8);
                try
                {
                    await WingGoalSeekVerb.ReadBoundedJsonAsync(deepPath);
                    throw new Exception("Expected WING-ARTIFACT-INVALID on MaxDepth > 16");
                }
                catch (ContractError ce) when (ce.Code == "WING-ARTIFACT-INVALID" && Cli.ExitForCode(ce.Code) == 2) { }

                // 4. Atomic write round-trip
                string okPath = Path.Combine(dir, "ok.json");
                await WingGoalSeekVerb.WriteAtomicUtf8Async(okPath, "{\"schemaVersion\":1}");
                using var okDoc = await WingGoalSeekVerb.ReadBoundedJsonAsync(okPath);
                if (okDoc.RootElement.GetProperty("schemaVersion").GetInt32() != 1)
                    throw new Exception("Atomic write round-trip failed");
            }
            finally
            {
                if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
            }
        });

        await RunCheck("Cli_WingPipeline_BriefStrategizeGoalSeekExplain_DeterministicAndLab01Clean", async () =>
        {
            string dir = TestTemp.NewDirectory("wing-pipe-");
            try
            {
                string briefPath = Path.Combine(dir, "brief.json");
                string stratPath = Path.Combine(dir, "strategy.json");
                string stratOutDir = Path.Combine(dir, "strat-foils");
                string reportPath = Path.Combine(dir, "report.json");
                string report2Path = Path.Combine(dir, "report2.json");
                string paretoDir = Path.Combine(dir, "pareto");
                Directory.CreateDirectory(stratOutDir);
                Directory.CreateDirectory(paretoDir);

                var w = new StringWriter();
                int exitBrief = await Cli.RunAsync([
                    "wing", "brief", "--discipline", "downwind", "--load-n", "1050",
                    "--speeds-kn", "9.5,14.0,19.5", "--depth-m", "0.45", "--max-span-m", "1.10",
                    "--area-cm2", "1060", "--fuselage-mm", "640", "--out", briefPath, "--json"
                ], w);
                if (exitBrief != 0) throw new Exception($"wing brief failed ({exitBrief}): {w}");

                w.GetStringBuilder().Clear();
                int exitStrat = await Cli.RunAsync([
                    "wing", "strategize", "--brief", briefPath, "--candidates", "2",
                    "--out", stratPath, "--out-dir", stratOutDir, "--json"
                ], w);
                if (exitStrat != 0) throw new Exception($"wing strategize failed ({exitStrat}): {w}");
                if (Directory.GetFiles(stratOutDir, "*.foil").Length != 2)
                    throw new Exception("Expected 2 .foil files in --out-dir");

                w.GetStringBuilder().Clear();
                int exitGoal1 = await Cli.RunAsync([
                    "wing", "goal-seek", "--strategy", stratPath, "--max-evals", "8", "--seed", "42",
                    "--out", reportPath, "--out-dir", paretoDir, "--json"
                ], w);
                if (exitGoal1 != 0) throw new Exception($"wing goal-seek 1 failed ({exitGoal1}): {w}");

                w.GetStringBuilder().Clear();
                int exitGoal2 = await Cli.RunAsync([
                    "wing", "goal-seek", "--strategy", stratPath, "--max-evals", "8", "--seed", "42",
                    "--out", report2Path, "--json"
                ], w);
                if (exitGoal2 != 0) throw new Exception($"wing goal-seek 2 failed ({exitGoal2}): {w}");

                string json1 = await File.ReadAllTextAsync(reportPath, Encoding.UTF8);
                string json2 = await File.ReadAllTextAsync(report2Path, Encoding.UTF8);
                if (json1.Contains(Environment.MachineName, StringComparison.OrdinalIgnoreCase) ||
                    json1.Contains(Environment.UserName, StringComparison.OrdinalIgnoreCase) ||
                    json1.Contains(":\\", StringComparison.Ordinal))
                    throw new Exception("PROOF-PII violation: OS path/username/hostname found in report JSON");

                using var d1 = JsonDocument.Parse(json1);
                using var d2 = JsonDocument.Parse(json2);
                string term1 = d1.RootElement.GetProperty("terminationReason").GetString()!;
                string term2 = d2.RootElement.GetProperty("terminationReason").GetString()!;
                if (term1 != "completed" || term2 != "completed")
                    throw new Exception($"Expected deterministic completion on both runs, got '{term1}' vs '{term2}'");
                if (d1.RootElement.GetProperty("feasibleCount").GetInt32() < 1)
                    throw new Exception("Expected >= 1 feasible candidate");
                string hash1 = d1.RootElement.GetProperty("candidates")[0].GetProperty("sourceBlake3").GetString()!;
                string hash2 = d2.RootElement.GetProperty("candidates")[0].GetProperty("sourceBlake3").GetString()!;
                if (hash1 != hash2) throw new Exception($"Non-deterministic repeat run hash: {hash1} vs {hash2}");

                // Explain both strategy and goal-seek reports (human + json) and check Lab01CopyLint
                w.GetStringBuilder().Clear();
                int exitExpStrat = await Cli.RunAsync(["wing", "explain", stratPath], w);
                if (exitExpStrat != 0) throw new Exception($"wing explain strategy failed ({exitExpStrat}): {w}");
                if (!Lab01CopyLint.CheckText(w.ToString()).Passed)
                    throw new Exception("LAB-01 violation in explain strategy stdout");

                w.GetStringBuilder().Clear();
                int exitExpReport = await Cli.RunAsync(["wing", "explain", reportPath], w);
                if (exitExpReport != 0) throw new Exception($"wing explain report failed ({exitExpReport}): {w}");
                string explainText = w.ToString();
                if (!Lab01CopyLint.CheckText(explainText).Passed)
                    throw new Exception($"LAB-01 violation in explain report stdout: {explainText}");
                if (!explainText.Contains("Tier2UnverifiedFor3dRans", StringComparison.Ordinal) &&
                    !explainText.Contains("3D RANS", StringComparison.Ordinal))
                    throw new Exception("Missing 3D RANS disclaimer in explain output");
            }
            finally
            {
                if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
            }
        });

        await RunCheck("Cli_WingGoalSeek_22Kn_FailsClosedOptSectionDragMissing", async () =>
        {
            var w = new StringWriter();
            int exit = await Cli.RunAsync([
                "wing", "goal-seek", "--discipline", "downwind", "--load-n", "1050",
                "--speeds-kn", "9.5,14.0,22.0", "--depth-m", "0.45", "--max-span-m", "1.10",
                "--area-cm2", "1060", "--candidates", "2", "--max-evals", "2", "--seed", "42", "--json"
            ], w);
            if (exit != 0) throw new Exception($"Expected exit 0 with infeasible report, got {exit}: {w}");
            using var doc = JsonDocument.Parse(w.ToString());
            if (doc.RootElement.GetProperty("feasibleCount").GetInt32() != 0)
                throw new Exception("Expected feasibleCount == 0 at 22.0 kn");
            bool allMissing = doc.RootElement.GetProperty("candidates").EnumerateArray()
                .All(c => c.GetProperty("refusalCode").GetString() == "OPT-SECTION-DRAG-MISSING");
            if (!allMissing) throw new Exception("Expected OPT-SECTION-DRAG-MISSING refusal on 22.0 kn");
        });

        // A person's own sentence on the command line: the wing of the words is written, holds the stated sizes, and says what it is and cannot do.
        foreach (var (name, words, ellipse, gull) in new[]
        {
            ("TheEllipse", "I want a sheared ellipse with a straight trailing edge and a round tip.", true, false),
            ("TheGull", "On the gull go with 5%.", false, true),
            ("Both", "A sheared ellipse with a straight trailing edge, a round tip and a 5 percent gull.", true, true),
            ("RoundedTipsAndAStraightTrailingEdge", "Rounded tips and a straight trailing edge.", true, false)
        })
            await RunCheck("Cli_WingWords_" + name, async () =>
            {
                string dir = TestTemp.NewDirectory("wing-words-");
                try
                {
                    var w = new StringWriter();
                    int exit = await Cli.RunAsync(["wing", "goal-seek", "--discipline", "surf", "--out-dir", dir,
                        "--prompt", "surf, 90 kg rider, 22 °C sea water, 10 to 20 kn, area 800 cm2, span under 890 mm. " + words], w);
                    string said = w.ToString(), slug = ellipse ? "sheared-ellipse-carve" : "surf-droop-carve", file = Path.Combine(dir, slug + ".foil");
                    if (exit != 0 || !File.Exists(file)) throw new Exception($"The wing of the words is not written ({exit}): {said}");
                    byte[] source = await File.ReadAllBytesAsync(file);
                    var size = WingEstimates.From(source, "check", 0);
                    var arch = WingArch.Of(source);
                    if (!(size.OverallSpanMeters < 0.89) || Math.Abs(size.AreaSquareMeters - 0.08) > 1e-4 || Math.Abs(arch.CrestShare - (gull ? 0.05 : 0)) > 5e-4)
                        throw new Exception($"Not the words: {size} {arch}");
                    if (ellipse && !(Math.Abs(size.TipChordBeforeRoundingMeters / size.RootChordMeters - 0.11) < 1e-3 && TipCornerState.Of(source) is { LeadingRadiusMeters: > 0.005, TrailingRadiusMeters: > 0.002 }))
                        throw new Exception($"No round, tapered tip: {size}");
                    string own = said[said.IndexOf($"({slug})", StringComparison.Ordinal)..];
                    foreach (string line in new[] { "  Your words chose this shape.", "  Area 800 cm2, span 889 mm, ", gull ? "  Gull: the leading edge stands highest 5.0 % of the half span (22 mm) above the root" : "  Drooped tips: the leading edge of the tip stands 8.0 %", "  The front wing alone carries 883 N from 9." })
                        if (!own.Contains(line, StringComparison.Ordinal)) throw new Exception($"Missing '{line}': {said}");
                }
                finally { Directory.Delete(dir, recursive: true); }
            });

        // The same words, typed or from a stored brief, give the same wing to the byte, with the sizes that they state.
        await RunCheck("Cli_WingBriefFile_GivesTheWingOfItsWords", async () =>
        {
            string dir = TestTemp.NewDirectory("wing-brief-file-");
            try
            {
                string[] said = ["--discipline", "surf", "--prompt", "surf, 90 kg rider, 22 °C sea water, 10 to 20 kn, area 800 cm2, span under 890 mm, rounded tips. An ellipse."];
                async Task<byte[]> Wing(string folder, params string[] args)
                {
                    var w = new StringWriter();
                    int exit = await Cli.RunAsync(["wing", "goal-seek", "--out-dir", Path.Combine(dir, folder), .. args], w);
                    string file = Path.Combine(dir, folder, "sheared-ellipse-carve.foil");
                    if (exit != 0 || !File.Exists(file)) throw new Exception($"{folder}: no ellipse ({exit}): {w}");
                    var size = WingEstimates.From(await File.ReadAllBytesAsync(file), "check", 0);
                    if (Math.Abs(size.AreaSquareMeters * 1e4 - 800) >= 0.5 || !(size.OverallSpanMeters < 0.89)) throw new Exception($"{folder}: {size.AreaSquareMeters * 1e4:0.0} cm2, {size.OverallSpanMeters * 1000:0.0} mm");
                    return await File.ReadAllBytesAsync(file);
                }
                string brief = Path.Combine(dir, "brief.json");
                var made = new StringWriter();
                if (await Cli.RunAsync(["wing", "brief", "--out", brief, .. said], made) != 0) throw new Exception($"no brief: {made}");
                byte[] typed = await Wing("typed", said), stored = await Wing("stored", "--brief", brief);
                if (!typed.AsSpan().SequenceEqual(stored)) throw new Exception("The stored brief gives another wing than its words.");
            }
            finally { Directory.Delete(dir, recursive: true); }
        });

        await RunCheck("Cli_WingGoalSeek_UnfreezeThickness_RequiresAndEnforcesStiffness", async () =>
        {
            var w = new StringWriter();
            int exitFail = await Cli.RunAsync([
                "wing", "goal-seek", "--discipline", "downwind", "--load-n", "1050",
                "--speeds-kn", "9.5,14.0,19.5", "--unfreeze-thickness", "--json"
            ], w);
            if (exitFail != 2 || !w.ToString().Contains("WING-STIFFNESS-REQUIRED", StringComparison.Ordinal))
                throw new Exception($"Expected exit 2 WING-STIFFNESS-REQUIRED, got {exitFail}: {w}");

            w.GetStringBuilder().Clear();
            int exitOk = await Cli.RunAsync([
                "wing", "goal-seek", "--discipline", "downwind", "--load-n", "1050",
                "--speeds-kn", "9.5,14.0,19.5", "--depth-m", "0.45", "--max-span-m", "1.10", "--area-cm2", "1060",
                "--candidates", "2", "--max-evals", "3", "--unfreeze-thickness", "--max-deflection-pct", "15.0", "--json"
            ], w);
            if (exitOk != 0) throw new Exception($"Expected exit 0 with stiffness gate, got {exitOk}: {w}");
        });

        await RunCheck("Cli_WingExplain_TamperedChunksRejectedAndByokPreviewWithStore", async () =>
        {
            string dir = TestTemp.NewDirectory("wing-tamper-");
            string storeDir = TestTemp.NewDirectory("wing-store-");
            try
            {
                string stratPath = Path.Combine(dir, "strategy.json");
                var w = new StringWriter();
                int exitStrat = await Cli.RunAsync([
                    "wing", "strategize", "--discipline", "downwind", "--load-n", "1050",
                    "--speeds-kn", "9.5,14.0,19.5", "--candidates", "2", "--out", stratPath, "--json"
                ], w);
                if (exitStrat != 0) throw new Exception($"strategize failed: {w}");

                // Tamper one chunk byte -> WING-ARTIFACT-TAMPERED (exit 2)
                string raw = await File.ReadAllTextAsync(stratPath, Encoding.UTF8);
                var node = System.Text.Json.Nodes.JsonNode.Parse(raw)!.AsObject();
                var chunks = node["candidates"]![0]!["foilDslBase64Chunks"]!.AsArray();
                string firstChunk = chunks[0]!.GetValue<string>();
                string badChunk = (firstChunk[0] == 'A' ? 'B' : 'A') + firstChunk[1..];
                chunks[0] = badChunk;
                string tamperedPath = Path.Combine(dir, "tampered.json");
                await File.WriteAllTextAsync(tamperedPath, node.ToJsonString(), new UTF8Encoding(false));

                w.GetStringBuilder().Clear();
                int exitTamper = await Cli.RunAsync(["wing", "explain", tamperedPath, "--json"], w);
                if (exitTamper != 2 || !w.ToString().Contains("WING-ARTIFACT-TAMPERED", StringComparison.Ordinal))
                    throw new Exception($"Expected exit 2 WING-ARTIFACT-TAMPERED, got {exitTamper}: {w}");

                // Stateless --byok preview with --store <dir> and PII redaction
                w.GetStringBuilder().Clear();
                int exitPreview = await Cli.RunAsync([
                    "wing", "strategize", "--discipline", "downwind", "--load-n", "1050",
                    "--speeds-kn", "9.5,14.0,19.5", "--byok", "--prompt", $"Wing for {Environment.UserName} on {Environment.MachineName}",
                    "--store", storeDir, "--json"
                ], w);
                if (exitPreview != 0) throw new Exception($"BYOK preview failed ({exitPreview}): {w}");
                string previewOut = w.ToString();
                if (!previewOut.Contains("payloadSha256", StringComparison.Ordinal) ||
                    !previewOut.Contains("previewOnly", StringComparison.Ordinal))
                    throw new Exception($"Missing preview fields: {previewOut}");
                if (Environment.UserName.Length >= 3 && previewOut.Contains(Environment.UserName, StringComparison.OrdinalIgnoreCase))
                    throw new Exception("Username leaked in BYOK preview");
                if (Environment.MachineName.Length >= 3 && previewOut.Contains(Environment.MachineName, StringComparison.OrdinalIgnoreCase))
                    throw new Exception("Hostname leaked in BYOK preview");

                // Confirmed BYOK without key in isolated --store -> explicit refusal/fallback disclosure (AI-01)
                using var prevDoc = JsonDocument.Parse(previewOut);
                string sha = prevDoc.RootElement.GetProperty("payloadSha256").GetString()!;
                w.GetStringBuilder().Clear();
                int exitByokFallback = await Cli.RunAsync([
                    "wing", "strategize", "--discipline", "downwind", "--load-n", "1050",
                    "--speeds-kn", "9.5,14.0,19.5", "--candidates", "2",
                    "--byok", "--prompt", "Downwind glide wing", "--confirm-payload-sha256", sha,
                    "--store", storeDir, "--json"
                ], w);
                if (exitByokFallback != 0) throw new Exception($"BYOK fallback failed ({exitByokFallback}): {w}");
                using var fbDoc = JsonDocument.Parse(w.ToString());
                if (!fbDoc.RootElement.GetProperty("fallbackDisclosed").GetBoolean())
                    throw new Exception("Expected fallbackDisclosed == true when BYOK has no key/eval");
                if (string.IsNullOrWhiteSpace(fbDoc.RootElement.GetProperty("fallbackReason").GetString()))
                    throw new Exception("Expected non-empty fallbackReason");

                // LEX-D slug check + IO-A zero temp file on non-existent target directory
                if (WingReportModels.IsValidSlug("../evil") || !WingReportModels.IsValidSlug("elliptical-gull-glide"))
                    throw new Exception("LEX-D slug check failed");
                try
                {
                    await WingGoalSeekVerb.WriteAtomicUtf8Async(Path.Combine(dir, "missing-sub", "out.json"), "{}");
                    throw new Exception("Expected DOC-IO for missing directory");
                }
                catch (ContractError ce) when (ce.Code == "DOC-IO" && Cli.ExitForCode(ce.Code) == 5) { }
                if (Directory.GetFiles(dir, "*.tmp").Length != 0)
                    throw new Exception("Leftover .tmp file after IO failure");
            }
            finally
            {
                if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
                if (Directory.Exists(storeDir)) Directory.Delete(storeDir, recursive: true);
            }
        });

        await RunCheck("Cli_WingGoalSeek_CancellationToken_Exits130Cleanly", async () =>
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(50));
            var w = new StringWriter();
            int exit = await Cli.RunAsync([
                "wing", "goal-seek", "--discipline", "downwind", "--load-n", "1050",
                "--speeds-kn", "9.5,14.0,19.5", "--candidates", "2", "--max-evals", "50", "--json"
            ], w, cts.Token);
            if (exit != 130 || !w.ToString().Contains("DOC-CANCELLED", StringComparison.Ordinal))
                throw new Exception($"Expected exit 130 DOC-CANCELLED, got {exit}: {w}");
        });

        return failures;
    }

    private static async Task<JsonDocument> PromptJson(string verb, string[] flags)
    {
        var output = new StringWriter { NewLine = "\n" };
        int exit = await Cli.RunAsync(["wing", verb, .. flags, "--candidates", "2", "--seed", "42", "--json"], output);
        if (exit != 0) throw new Exception($"{verb} exit {exit}: {output}");
        return JsonDocument.Parse(output.ToString());
    }

    private static void Notice(JsonElement[] numbers, string words, bool used, string? source, params string[] message)
    {
        bool ok = numbers.Any(n =>
            n.GetProperty("words").GetString()!.Contains(words, StringComparison.OrdinalIgnoreCase) &&
            n.GetProperty("used").GetBoolean() == used &&
            n.GetProperty("source").GetString() == source &&
            message.All(part => n.GetProperty("message").GetString()!.Contains(part, StringComparison.OrdinalIgnoreCase)));
        if (!ok)
            throw new Exception($"{words}: expected {used}/{source}/{string.Join(", ", message)}, got {string.Join(", ", numbers.Select(n => n.ToString()))}");
    }

    private static void NoticeEnds(JsonElement[] numbers, string words, bool used, string prefix, string suffix)
    {
        bool ok = numbers.Any(n =>
            n.GetProperty("words").GetString()!.Contains(words, StringComparison.OrdinalIgnoreCase) &&
            n.GetProperty("used").GetBoolean() == used &&
            n.GetProperty("message").GetString()!.Contains(prefix, StringComparison.OrdinalIgnoreCase) &&
            n.GetProperty("message").GetString()!.EndsWith(suffix, StringComparison.OrdinalIgnoreCase));
        if (!ok)
            throw new Exception($"{words}: expected '{prefix}' ... '{suffix}' in {string.Join(", ", numbers.Select(n => n.ToString()))}");
    }

    private static void Equal(double expected, double actual, string field)
    {
        if (!(Math.Abs(expected - actual) <= 1e-8)) throw new Exception($"{field}: expected {expected}, got {actual}");
    }
}
