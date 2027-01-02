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
                Notice(usedNums, "tip chord 25 % of root", true, "--prompt", "used as --taper 0.25");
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
                    NoticeEnds(nums, "tip chord 25 % of root", true, "used as --taper 0.25", "replaces 0.35 of the saved brief");
                }

                using var fromStrat = await PromptJson("goal-seek", ["--strategy", stratPath, "--prompt", "rider 92 kg"]);
                Equal(92 * 9.80665, fromStrat.RootElement.GetProperty("brief").GetProperty("loadN").GetDouble(), "replaced strategy load");
                NoticeEnds(fromStrat.RootElement.GetProperty("promptNumbers").EnumerateArray().ToArray(), "rider 92 kg", true, "used as --mass-kg 92", "of the saved brief");
            }
            finally { if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true); }
        });

        await RunCheck("Cli_WingPrompt_P5_NoFlagFieldsNamedNotUsed", async () =>
        {
            const string prompt = "aspect ratio 9; rounded tips, radius 2 mm; root thickness 11 %; root chord 115 mm; tip chord 25 mm; cavitation 19 kn; span at least 900 mm; area under 1100 cm2; depth at least 0.5 m; tip chord at most 25 % of root; wind 22 kn; mast 80 cm; kit 8 kg; \"span 800 mm\"";
            foreach (string verb in new[] { "strategize", "goal-seek" })
            {
                using var doc = await PromptJson(verb, ["--discipline", "downwind", "--speeds-kn", "10,14,18", "--prompt", prompt]);
                var b = doc.RootElement.GetProperty("brief");
                if (b.TryGetProperty("targetRootThicknessPercent", out var tc) && tc.ValueKind != JsonValueKind.Null)
                    throw new Exception("Root thickness bypassed the table: " + tc);
                var nums = doc.RootElement.GetProperty("promptNumbers").EnumerateArray().ToArray();
                if (nums.Any(n => n.GetProperty("used").GetBoolean()))
                    throw new Exception("An unsupported field was marked used: " + doc.RootElement.GetProperty("promptNumbers"));
                foreach (string w in new[] { "aspect ratio 9", "radius 2 mm", "root thickness 11 %", "root chord 115 mm", "tip chord 25 mm", "cavitation 19 kn", "span at least 900 mm", "area under 1100 cm2", "depth at least 0.5 m", "tip chord at most 25 % of root", "wind 22 kn", "mast 80 cm", "kit 8 kg", "800" })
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
            foreach (string w in new[] { "span 900 to 1100 mm", "area 900 cm 2 to 1200 cm 2", "tip chord 20 to 30 % of root" })
                Notice(nums, w, false, null, "not used:", "range");
            var human = new StringWriter();
            if (await Cli.RunAsync(["wing", "strategize", "--discipline", "downwind", "--speeds-kn", "10,14,18", "--prompt", ranges, "--candidates", "2", "--seed", "42"], human) != 0)
                throw new Exception("human ranges failed: " + human);
            if (!human.ToString().Contains("Stated \"area 900 cm 2 to 1200 cm 2\": not used:", StringComparison.Ordinal))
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
            Notice(orNums, "area 99999 to 100000 cm2", false, null, "not used:", "range");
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

        await RunCheck("Cli_WingPrompt_P9_BaselineBytesFixturesMatchCb1fb56db", async () =>
        {
            string fixtures = Path.Combine(RepoRoot(), "tests", "CfdWorkbench.Cli.Tests", "Fixtures", "wing-cb1fb56db");
            string storeDir = TestTemp.NewDirectory("wing-p9-store-");
            try
            {
                (string File, int Exit, string[] Args, bool NormWall)[] cases =
                [
                    ("usage.txt", 2, ["wing"], false),
                    ("usage.txt", 2, ["wing", "--help"], false),
                    ("strategize-no-prompt-human.txt", 0, ["wing", "strategize", "--discipline", "downwind", "--load-n", "1050", "--speeds-kn", "10,14,18", "--candidates", "2", "--seed", "42"], false),
                    ("strategize-no-prompt-json.json", 0, ["wing", "strategize", "--discipline", "downwind", "--load-n", "1050", "--speeds-kn", "10,14,18", "--candidates", "2", "--seed", "42", "--json"], true),
                    ("strategize-words-prompt-human.txt", 0, ["wing", "strategize", "--discipline", "downwind", "--load-n", "1050", "--speeds-kn", "10,14,18", "--candidates", "2", "--seed", "42", "--prompt", "easy and stable"], false),
                    ("strategize-words-prompt-json.json", 0, ["wing", "strategize", "--discipline", "downwind", "--load-n", "1050", "--speeds-kn", "10,14,18", "--candidates", "2", "--seed", "42", "--prompt", "easy and stable", "--json"], true),
                    ("strategize-empty-prompt-json.json", 0, ["wing", "strategize", "--discipline", "downwind", "--load-n", "1050", "--speeds-kn", "10,14,18", "--candidates", "2", "--seed", "42", "--prompt", "", "--json"], true),
                    ("goalseek-no-prompt-human.txt", 0, ["wing", "goal-seek", "--discipline", "downwind", "--load-n", "1050", "--speeds-kn", "10,14,18", "--candidates", "2", "--max-evals", "4", "--seed", "42"], false),
                    ("goalseek-no-prompt-json.json", 0, ["wing", "goal-seek", "--discipline", "downwind", "--load-n", "1050", "--speeds-kn", "10,14,18", "--candidates", "2", "--max-evals", "4", "--seed", "42", "--json"], true),
                    ("goalseek-words-prompt-human.txt", 0, ["wing", "goal-seek", "--discipline", "downwind", "--load-n", "1050", "--speeds-kn", "10,14,18", "--candidates", "2", "--max-evals", "4", "--seed", "42", "--prompt", "easy and stable"], false),
                    ("goalseek-words-prompt-json.json", 0, ["wing", "goal-seek", "--discipline", "downwind", "--load-n", "1050", "--speeds-kn", "10,14,18", "--candidates", "2", "--max-evals", "4", "--seed", "42", "--prompt", "easy and stable", "--json"], true),
                    ("goalseek-empty-prompt-json.json", 0, ["wing", "goal-seek", "--discipline", "downwind", "--load-n", "1050", "--speeds-kn", "10,14,18", "--candidates", "2", "--max-evals", "4", "--seed", "42", "--prompt", "", "--json"], true),
                    ("strategize-byok-preview-human.txt", 0, ["wing", "strategize", "--discipline", "downwind", "--load-n", "1050", "--speeds-kn", "10,14,18", "--byok", "--prompt", "Downwind glide wing", "--store", storeDir], false),
                    ("strategize-byok-preview-json.json", 0, ["wing", "strategize", "--discipline", "downwind", "--load-n", "1050", "--speeds-kn", "10,14,18", "--byok", "--prompt", "Downwind glide wing", "--store", storeDir, "--json"], false),
                    ("strategize-byok-no-prompt-error.json", 2, ["wing", "strategize", "--discipline", "downwind", "--load-n", "1050", "--speeds-kn", "10,14,18", "--byok", "--json"], false),
                    ("strategize-byok-conflict-error.json", 2, ["wing", "strategize", "--discipline", "downwind", "--load-n", "1050", "--mass-kg", "90", "--speeds-kn", "10,14,18", "--byok", "--prompt", "easy and stable", "--json"], false),
                    ("strategize-byok-blank-speeds-error.json", 2, ["wing", "strategize", "--discipline", "downwind", "--load-n", "1050", "--speeds-kn", "", "--byok", "--prompt", "easy and stable", "--json"], false),
                    ("err-conflict.json", 2, ["wing", "strategize", "--discipline", "downwind", "--load-n", "1050", "--mass-kg", "90", "--speeds-kn", "10,14,18", "--prompt", "easy and stable", "--json"], false),
                    ("err-blank-speeds.json", 2, ["wing", "strategize", "--discipline", "downwind", "--load-n", "1050", "--speeds-kn", "", "--prompt", "easy and stable", "--json"], false),
                    ("err-missing-discipline.json", 2, ["wing", "strategize", "--speeds-kn", "10,14,18", "--json"], false),
                    ("err-brief-and-flags.json", 2, ["wing", "strategize", "--brief", "missing.json", "--load-n", "1050", "--json"], false),
                ];
                foreach (var (file, expectedExit, cliArgs, normWall) in cases)
                {
                    var w = new StringWriter { NewLine = "\n" };
                    int exit = await Cli.RunAsync(cliArgs, w);
                    if (exit != expectedExit) throw new Exception($"{file}: expected exit {expectedExit}, got {exit}: {w}");
                    string actual = w.ToString().Replace("\r\n", "\n");
                    if (normWall) actual = Regex.Replace(actual, @"(""wallMs"":\s*)[0-9]+(?:\.[0-9]+)?(?:[eE][+-]?[0-9]+)?", "${1}0");
                    byte[] expectedBytes = await File.ReadAllBytesAsync(Path.Combine(fixtures, file));
                    byte[] actualBytes = Encoding.UTF8.GetBytes(actual);
                    if (!expectedBytes.SequenceEqual(actualBytes))
                        throw new Exception($"{file}: byte mismatch vs cb1fb56db (expected {expectedBytes.Length} B, got {actualBytes.Length} B)");
                }
                string usage = await File.ReadAllTextAsync(Path.Combine(fixtures, "usage.txt"));
                if (!usage.Contains("--byok --prompt <text>", StringComparison.Ordinal))
                    throw new Exception("Usage lost '--byok --prompt <text>'");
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
                const string prompt = "aspect ratio 9; area 1100 cm2; fresh water at 18 C; salt water";
                string[] baseArgs = ["wing", "strategize", "--discipline", "downwind", "--load-n", "1050", "--speeds-kn", "10,14,18", "--area-cm2", "1200", "--water", "salt", "--byok", "--prompt", prompt, "--store", storeDir];

                var prevJson = new StringWriter();
                if (await Cli.RunAsync([.. baseArgs, "--json"], prevJson) != 0) throw new Exception("byok preview json: " + prevJson);
                using var prevDoc = JsonDocument.Parse(prevJson.ToString());
                Equal(18, prevDoc.RootElement.GetProperty("water").GetProperty("temperatureC").GetDouble(), "byok preview temp");
                Equal(DisciplinePresets.DefaultSaltWater15C.SalinityGPerKg, prevDoc.RootElement.GetProperty("water").GetProperty("salinityGPerKg").GetDouble(), "byok preview salt");
                var pnums = prevDoc.RootElement.GetProperty("promptNumbers").EnumerateArray().ToArray();
                Notice(pnums, "18 C", true, "--prompt", "used as --water-temp 18");
                Notice(pnums, "aspect ratio 9", false, null, "not used by this command; the assistant reads your words");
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
                Notice(rnums, "aspect ratio 9", false, null, "not used by this command; the assistant reads your words");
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

    private static string RepoRoot()
    {
        for (string? dir = Environment.CurrentDirectory; dir != null; dir = Path.GetDirectoryName(dir))
            if (File.Exists(Path.Combine(dir, "CFDWorkbench.slnx"))) return dir;
        for (string? dir = AppContext.BaseDirectory; dir != null; dir = Path.GetDirectoryName(dir))
            if (File.Exists(Path.Combine(dir, "CFDWorkbench.slnx"))) return dir;
        throw new DirectoryNotFoundException("Could not locate repo root CFDWorkbench.slnx");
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
