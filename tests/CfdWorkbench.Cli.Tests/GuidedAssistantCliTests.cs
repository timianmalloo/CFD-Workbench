using System.Text.Json;
using CfdWorkbench.Cli;
using CfdWorkbench.Core.Assistant;

/// <summary>
/// CLI tests for Option A <c>cfd-workbench assistant guide</c> and <c>assistant preview --kind contextual-qa</c>.
/// </summary>
internal static class GuidedAssistantCliTests
{
    public static async Task<int> RunAsync()
    {
        int failures = 0;
        failures += await RunCheckAsync("Cli_AssistantGuide_Example_ReturnsTier0HintsJson", GuideExampleJsonAsync);
        failures += await RunCheckAsync("Cli_AssistantPreview_ContextualQa_IncludesContract", PreviewContextualQaAsync);
        return failures;
    }

    private static async Task<int> RunCheckAsync(string name, Func<Task> check)
    {
        try
        {
            await check();
            Console.WriteLine("PASS " + name);
            return 0;
        }
        catch (Exception ex)
        {
            Console.WriteLine("FAIL " + name + " " + ex.GetType().Name + ": " + ex.Message);
            return 1;
        }
    }

    private static async Task GuideExampleJsonAsync()
    {
        var output = new StringWriter();
        int exit = await Cli.RunAsync(["assistant", "guide", "example", "--json"], output);
        if (exit != 0)
            throw new Exception($"Expected exit 0, got {exit}: {output}");

        using var doc = JsonDocument.Parse(output.ToString());
        var root = doc.RootElement;
        if (root.GetProperty("schemaVersion").GetInt32() != 1)
            throw new Exception("schemaVersion != 1");
        if (root.GetProperty("tokensUsed").GetInt32() != 0)
            throw new Exception("Tier-0 guide must use 0 tokens");
        var hints = root.GetProperty("hints");
        if (hints.GetArrayLength() < 3)
            throw new Exception($"Expected >= 3 hints, got {hints.GetArrayLength()}");
        foreach (var h in hints.EnumerateArray())
        {
            string title = h.GetProperty("title").GetString() ?? "";
            string why = h.GetProperty("whyText").GetString() ?? "";
            if (!Lab01CopyLint.CheckText(title).Passed || !Lab01CopyLint.CheckText(why).Passed)
                throw new Exception($"LAB-01 violation in CLI guide hint: {title} / {why}");
        }
    }

    private static async Task PreviewContextualQaAsync()
    {
        string tempStore = Path.Combine(Path.GetTempPath(), "cfdw-guided-cli-" + Guid.NewGuid().ToString("N"));
        try
        {
            var output = new StringWriter();
            int exit = await Cli.RunAsync(
                ["assistant", "preview", "--area", "cad", "--kind", "contextual-qa", "--prompt", "Why is my takeoff speed 10 kn?", "--store", tempStore, "--json"],
                output);
            if (exit != 0)
                throw new Exception($"Expected exit 0, got {exit}: {output}");
            using var doc = JsonDocument.Parse(output.ToString());
            var root = doc.RootElement;
            if (root.GetProperty("proposalKind").GetString() != "ContextualQa")
                throw new Exception("Expected ContextualQa proposalKind");
            string wire = root.GetProperty("canonicalWirePreview").GetString() ?? "";
            if (!wire.Contains("contextual-qa", StringComparison.Ordinal))
                throw new Exception("Wire preview missing contextual-qa response contract");
        }
        finally
        {
            if (Directory.Exists(tempStore)) Directory.Delete(tempStore, recursive: true);
        }
    }
}
