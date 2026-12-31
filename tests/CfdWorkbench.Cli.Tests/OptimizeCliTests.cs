using System.Text.Json;
using CfdWorkbench.Analysis;
using CfdWorkbench.Analysis.Optimization;
using CfdWorkbench.Cli;

/// <summary>
/// Area 4 Optimization CLI parity tests (T-OPT-08 in docs/design/local-optimization.md §5):
/// <c>optimize preview</c>, <c>optimize run --out</c>, <c>inspect --optimizations</c>, and single-point refusal exit 2.
/// </summary>
internal static class OptimizeCliTests
{
    internal static async Task<int> RunAsync()
    {
        int failures = 0;
        failures += await CheckAsync("Cli_OptimizePreviewRunInspect_EndToEndParity", T_Opt08_PreviewRunInspectAsync);
        failures += await CheckAsync("Cli_OptimizeSinglePoint_RefusedWithSpecA59String", T_Opt08_SinglePointRefusedAsync);
        failures += await CheckAsync("Cli_OptimizeEstimator_BendingNotJudgedStated_StatedLimitRefusedByName", EstimatorBendingStatedAsync);
        failures += await CheckAsync("Cli_OptimizeDefaultRun_StiffnessScreen_RefusalsCountedAndStated", StiffnessScreenStatedAsync);
        failures += await CheckAsync("Cli_OptimizeStatedLimit_RunInspectAndRefusals", StatedLimitAsync);
        failures += await CheckAsync("Cli_InspectOptimizations_CountsSofterAndNotSizedApart", InspectCountsAsync);
        return failures;
    }

    // Ruling 334 T3-4 on the console: the CLI's default tier is the Estimator and its bending limit is on by default, so the preview and
    // the result say the limit was not judged; a spec that writes the limit in states it, and the Estimator refuses it by name.
    private static async Task EstimatorBendingStatedAsync()
    {
        var method = new ProductWingMethod(Settings.WithStations(Settings.Default with { NSpanPerHalf = 8, NChord = 2 }));
        var host = new AnalysisHost(method, WaterTable.At);
        string statement = OptimizationCopy.BendingNotJudgedStatement;
        string spec = """{"name":"T3-4","maxEvaluations":4,"wallBudgetSeconds":600,"seed":5}""";

        var preview = new StringWriter();
        Require(await Cli.RunAsync(["optimize", "preview", "example", "--spec", spec], preview, CancellationToken.None, host) == 0, $"default preview: {preview}");
        using (var doc = JsonDocument.Parse(preview.ToString()))
        {
            Require(doc.RootElement.GetProperty("tier").GetString() == CfdWorkbench.Core.SweepRecords.TierEstimator, "the console's default tier is the Estimator");
            Require(doc.RootElement.GetProperty("tierEnvelope").GetString()!.Contains(statement, StringComparison.Ordinal), $"the setup says the limit is not judged: {preview}");
        }

        var run = new StringWriter();
        Require(await Cli.RunAsync(["optimize", "run", "example", "--spec", spec], run, CancellationToken.None, host) == 0, $"default run: {run}");
        using (var doc = JsonDocument.Parse(run.ToString()))
        {
            Require(doc.RootElement.GetProperty("feasibleCount").GetInt32() > 0, $"the run has feasible designs: {run}");
            string notJudged = doc.RootElement.GetProperty("notJudged").GetString()!;
            Require(notJudged == $"{statement} {Screen} Structure: not assessed.", $"its result says the limit was not judged, the stiffness screen and that structure is not assessed: {run}");
        }

        var stated = new StringWriter();
        string statedSpec = """{"name":"T3-4","maxEvaluations":4,"wallBudgetSeconds":600,"seed":5,"includeRootBendingProxy":true}""";
        Require(await Cli.RunAsync(["optimize", "preview", "example", "--spec", statedSpec], stated, CancellationToken.None, host) == 2, $"stated limit: {stated}");
        using (var doc = JsonDocument.Parse(stated.ToString()))
        {
            Require(doc.RootElement.GetProperty("code").GetString() == OptimizationValidator.StructuralUnmodelledCode, $"refused by name: {stated}");
            Require(doc.RootElement.GetProperty("reason").GetString() == OptimizationCopy.BendingNeedsStripsRefusal, "in words");
        }
    }

    // COPY-2161, word for word.
    private const string Screen = "Stiffness screen: a design that bends more at the tip than the starting wing under the same fixed load is not returned (beam estimate, solid section). The starting wing itself is not judged.";

    // FR-204 on the console: a default run of the wing whose default run returned a softer wing now refuses designs, counts them and says so.
    private static async Task StiffnessScreenStatedAsync()
    {
        var host = new AnalysisHost(new ProductWingMethod(), WaterTable.At);
        var run = new StringWriter();
        Require(await Cli.RunAsync(["optimize", "run", "docs/proof/fr077-speed-range/tapered.foil", "--spec", """{"wallBudgetSeconds":600}"""], run, CancellationToken.None, host) == 0, $"default run: {run}");
        using var doc = JsonDocument.Parse(run.ToString());
        Require(doc.RootElement.GetProperty("stiffnessRule").GetProperty("rule").GetString() == "relative-floor", $"the result names its rule: {run}");
        var refused = doc.RootElement.GetProperty("stiffnessRefusals");
        Require(refused.GetProperty("overRule").GetInt32() > 0 && refused.GetProperty("notSized").GetInt32() == 0, $"the result counts the designs refused as softer: {run}");
        Require(doc.RootElement.GetProperty("candidateCount").GetInt32() > 0, $"at least the starting wing is returned: {run}");
        Require(doc.RootElement.GetProperty("notJudged").GetString()!.EndsWith($"{Screen} Structure: not assessed.", StringComparison.Ordinal), $"the result says the screen is active and relative: {run}");
    }

    // OP r2b on the console: a stated limit stands in the record with its value, and both refusals of it are in words.
    private static async Task StatedLimitAsync()
    {
        var host = new AnalysisHost(new ProductWingMethod(), WaterTable.At);
        const string wing = "docs/proof/fr077-speed-range/tapered.foil";
        string path = TestTemp.Combine(Guid.NewGuid().ToString("N") + "-limit.cfdw");
        try
        {
            var run = new StringWriter();
            Require(await Cli.RunAsync(["optimize", "run", wing, "--spec", """{"wallBudgetSeconds":600,"maxTipDeflectionPercentSemispan":0.5}""", "--out", path], run, CancellationToken.None, host) == 0, $"run with a limit: {run}");
            var inspect = new StringWriter();
            Require(await Cli.RunAsync(["inspect", path, "--optimizations"], inspect, CancellationToken.None, host) == 0, $"inspect: {inspect}");
            using var ran = JsonDocument.Parse(run.ToString());
            using var read = JsonDocument.Parse(inspect.ToString());
            var record = read.RootElement.GetProperty("optimizations")[0];
            foreach (var (surface, words) in new[] { (ran.RootElement, "notJudged"), (record, "statement") })
            {
                var rule = surface.GetProperty("stiffnessRule");
                Require(rule.GetProperty("rule").GetString() == "stated-limit" && rule.GetProperty("maxTipDeflectionPercentSemispan").GetDouble() == 0.5, $"the rule and its value: {surface}");
                string text = surface.GetProperty(words).GetString()!;
                Require(text.Contains("Stiffness limit: a design that bends more than 0.5 % of the semispan", StringComparison.Ordinal)
                    && text.Contains("The starting wing bends 0.09 % in the same estimate.", StringComparison.Ordinal)
                    && !text.Contains(Screen, StringComparison.Ordinal) && text.EndsWith(" Structure: not assessed.", StringComparison.Ordinal), $"{words}: {text}");
            }
        }
        finally { File.Delete(path); }

        foreach (var (limit, code) in new[] { ("0.01", "OPT-STIFFNESS-LIMIT-START"), ("0", "OPT-STIFFNESS-LIMIT-RANGE"), ("-2", "OPT-STIFFNESS-LIMIT-RANGE") })
        {
            var refused = new StringWriter();
            Require(await Cli.RunAsync(["optimize", "run", wing, "--spec", $"{{\"maxTipDeflectionPercentSemispan\":{limit}}}"], refused, CancellationToken.None, host) == 2, $"{limit}: {refused}");
            using var doc = JsonDocument.Parse(refused.ToString());
            Require(doc.RootElement.GetProperty("code").GetString() == code && doc.RootElement.GetProperty("reason").GetString()!.Length > 0, $"{limit} is refused by name: {refused}");
        }
    }

    // OP r2b check 8 on the console: a hand-made record, two softer and one not sized. The base's own project gives the record.
    private static async Task InspectCountsAsync()
    {
        string text = await File.ReadAllTextAsync(Path.Combine("tests", "CfdWorkbench.Core.Tests", "Fixtures", "optimization", "default-run-925c6363.cfdw"));
        const string softer = "\"refusalCode\": \"OPT-STIFFNESS-DEFLECTION\"";
        Require(text.Split(softer).Length == 3, "fixture: the base's run refused two designs as softer");
        int third = text.LastIndexOf("\"evaluationIndex\": 11,", text.IndexOf("\"candidates\"", StringComparison.Ordinal), StringComparison.Ordinal);
        int feasible = text.IndexOf("\"feasible\": true,", third, StringComparison.Ordinal);
        int end = text.IndexOf("\"objectiveScalar\"", feasible, StringComparison.Ordinal);
        Require(third > 0 && feasible > third && end > feasible, "fixture: evaluation 11 is a feasible one");
        string path = TestTemp.Combine(Guid.NewGuid().ToString("N") + "-counts.cfdw");
        try
        {
            await File.WriteAllTextAsync(path, text[..feasible] + "\"feasible\": false,\n          \"refusalCode\": \"STIFFNESS-POLYGON\",\n          " + text[end..]);
            var inspect = new StringWriter();
            Require(await Cli.RunAsync(["inspect", path, "--optimizations"], inspect, CancellationToken.None, null) == 0, $"inspect: {inspect}");
            using var doc = JsonDocument.Parse(inspect.ToString());
            var record = doc.RootElement.GetProperty("optimizations")[0];
            Require(record.GetProperty("integrity").GetString() == "Intact" && record.GetProperty("stiffnessRule").GetProperty("rule").GetString() == "not-recorded", $"the older record stores no rule: {record}");
            var counts = record.GetProperty("stiffnessRefusals");
            Require(counts.GetProperty("overRule").GetInt32() == 2 && counts.GetProperty("notSized").GetInt32() == 1, $"two softer and one not sized: {counts}");

            // Twist alone was free in this older record: no rule was due, so it reads "none" and has no count.
            File.Copy(Path.Combine("tests", "CfdWorkbench.Core.Tests", "Fixtures", "optimization", "vlm-checked-rung.cfdw"), path, overwrite: true);
            var twist = new StringWriter();
            Require(await Cli.RunAsync(["inspect", path, "--optimizations"], twist, CancellationToken.None, null) == 0, $"inspect: {twist}");
            using var twistDoc = JsonDocument.Parse(twist.ToString());
            var none = twistDoc.RootElement.GetProperty("optimizations")[0];
            Require(none.GetProperty("stiffnessRule").GetProperty("rule").GetString() == "none" && none.GetProperty("stiffnessRefusals").ValueKind == JsonValueKind.Null, $"no screen was due: {none}");
        }
        finally { File.Delete(path); }
    }

    private static async Task T_Opt08_PreviewRunInspectAsync()
    {
        var method = new ProductWingMethod(Settings.WithStations(Settings.Default with { NSpanPerHalf = 8, NChord = 2 }));
        var host = new AnalysisHost(method, WaterTable.At);
        string specJson = """{"name":"CLI opt","tier":"estimator","maxEvaluations":8,"wallBudgetSeconds":600,"seed":11}""";

        string inPath = TestTemp.Combine(Guid.NewGuid().ToString("N") + "-in.cfdw.json");
        string outPath = TestTemp.Combine(Guid.NewGuid().ToString("N") + "-out.cfdw.json");
        try
        {
            using (var seedSession = new CfdWorkbench.Core.AuthoringSession())
            {
                seedSession.Open(CfdWorkbench.Core.FoilSource.NewDefault(), Guid.NewGuid().ToString("D"), false);
                byte[] img = seedSession.SaveImage();
                using var seedStore = new CfdWorkbench.Persistence.ProjectStore(seedSession);
                var saved = await seedStore.SaveAsync(inPath, new CfdWorkbench.Persistence.SaveRequest(img, null, Guid.NewGuid().ToString("D")), CancellationToken.None);
                Require(saved.Code == "OK", $"seed save failed: {saved.Code}");
                seedSession.AcknowledgeSaved(img);
            }

            var previewOut = new StringWriter();
            int previewExit = await Cli.RunAsync(["optimize", "preview", inPath, "--spec", specJson], previewOut, CancellationToken.None, host);
            Require(previewExit == 0, $"optimize preview exit={previewExit}: {previewOut}");
            using var previewDoc = JsonDocument.Parse(previewOut.ToString());
            string expectedDefHash = previewDoc.RootElement.GetProperty("definitionHash").GetString()!;
            Require(previewDoc.RootElement.GetProperty("canQueue").GetBoolean(), "preview canQueue=true");

            var runOut = new StringWriter();
            int runExit = await Cli.RunAsync(["optimize", "run", inPath, "--spec", specJson, "--out", outPath], runOut, CancellationToken.None, host);
            Require(runExit == 0, $"optimize run exit={runExit}: {runOut}");
            using var runDoc = JsonDocument.Parse(runOut.ToString());
            Require(runDoc.RootElement.GetProperty("definitionHash").GetString() == expectedDefHash, "preview/run definitionHash parity");
            int evalsRun = runDoc.RootElement.GetProperty("evaluationsRun").GetInt32();
            string termReason = runDoc.RootElement.GetProperty("terminationReason").GetString() ?? "";
            Require(evalsRun == 8, $"expected 8 evaluations, got {evalsRun} (termination={termReason})");
            Require(runDoc.RootElement.GetProperty("candidateCount").GetInt32() >= 1, "at least 1 candidate");

            var inspectOut = new StringWriter();
            int inspectExit = await Cli.RunAsync(["inspect", outPath, "--optimizations"], inspectOut, CancellationToken.None, host);
            Require(inspectExit == 0, $"inspect --optimizations exit={inspectExit}: {inspectOut}");
            using var inspDoc = JsonDocument.Parse(inspectOut.ToString());
            Require(inspDoc.RootElement.GetProperty("optimizationCount").GetInt32() == 1, "1 optimization persisted");
            var inspected = inspDoc.RootElement.GetProperty("optimizations")[0];
            Require(inspected.GetProperty("integrity").GetString() == "Intact", "integrity Intact");
            // OP r2b, F7: a stored record is never listed without what it does and does not judge; the last words are COPY-2160.
            string? words = inspected.TryGetProperty("statement", out var statement) ? statement.GetString() : null;
            Require(words is not null && words.StartsWith(OptimizationCopy.BendingNotJudgedStatement, StringComparison.Ordinal)
                && words.Contains(" Stiffness screen: ", StringComparison.Ordinal) && words.EndsWith(" Structure: not assessed.", StringComparison.Ordinal),
                $"inspect states what the record judges: '{words}'");
        }
        finally
        {
            if (File.Exists(inPath)) File.Delete(inPath);
            if (File.Exists(outPath)) File.Delete(outPath);
        }
    }

    private static async Task T_Opt08_SinglePointRefusedAsync()
    {
        var method = new ProductWingMethod(Settings.WithStations(Settings.Default with { NSpanPerHalf = 8, NChord = 2 }));
        var host = new AnalysisHost(method, WaterTable.At);
        string singleJson = """{"points":[{"id":"P1","label":"Only one","speedMs":8.0,"requiredLoadN":800.0}]}""";
        var sw = new StringWriter();
        int exit = await Cli.RunAsync(["optimize", "preview", "example", "--spec", singleJson], sw, CancellationToken.None, host);
        Require(exit == 2, $"single-point CLI preview expected exit 2 got {exit}");
        using var doc = JsonDocument.Parse(sw.ToString());
        Require(doc.RootElement.GetProperty("reason").GetString() == OptimizationCopy.SinglePointRefusal, "exact Spec A5.9 refusal");
    }

    private static async Task<int> CheckAsync(string name, Func<Task> body)
    {
        try
        {
            await body();
            Console.WriteLine("PASS " + name);
            return 0;
        }
        catch (Exception ex)
        {
            Console.WriteLine("FAIL " + name + ": " + ex.Message);
            return 1;
        }
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }
}
