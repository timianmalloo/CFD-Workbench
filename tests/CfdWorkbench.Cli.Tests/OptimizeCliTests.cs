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
        Require(doc.RootElement.TryGetProperty("stiffnessRefusals", out var refused) && refused.GetInt32() > 0, $"the result counts the designs refused as softer: {run}");
        Require(doc.RootElement.GetProperty("candidateCount").GetInt32() > 0, $"at least the starting wing is returned: {run}");
        Require(doc.RootElement.GetProperty("notJudged").GetString()!.EndsWith($"{Screen} Structure: not assessed.", StringComparison.Ordinal), $"the result says the screen is active and relative: {run}");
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
            Require(inspDoc.RootElement.GetProperty("optimizations")[0].GetProperty("integrity").GetString() == "Intact", "integrity Intact");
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
