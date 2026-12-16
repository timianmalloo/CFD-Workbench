using CfdWorkbench.Cli;
using CfdWorkbench.Core.SolverSetup;

/// <summary>
/// Ruling 339 (OQ-3): <c>cfd-run run</c> with no <c>--distro</c> takes the distro the product's own rule picks from Solver
/// setup's survey (the neutral name first, then the hand-installed <c>-arm64</c> one), never a fixed name, and its help says so.
/// The rule's behaviour, including this laptop's survey resolving to <c>-arm64</c>, is checked in the Analysis harness
/// (DistroName_CliDefault_FromTheSetupSurvey_ThisLaptopResolvesArm64); nothing here starts WSL.
/// </summary>
internal static class DistroNameCliTests
{
    public static async Task<int> RunAsync() =>
        await RunOne("DistroNameCli_CfdRunDefault_TakesTheSetupRule_HelpNamesBothNames", CheckDefaultAsync);

    private static async Task<int> RunOne(string name, Func<Task> check)
    {
        try
        {
            await check();
            Console.WriteLine("PASS " + name);
            return 0;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"FAIL {name} {ex.GetType().Name}: {ex.Message}");
            return 1;
        }
    }

    private static async Task CheckDefaultAsync()
    {
        var help = new StringWriter();
        await Cli.RunAsync(["cfd-run", "bogus"], help);
        string text = help.ToString();
        Require(text.Contains($"{RouteCatalogue.WslDistroName}, then {RouteCatalogue.LegacyArm64WslDistroName}", StringComparison.Ordinal),
            "the cfd-run help names both distro names in the order they are tried: " + text);

        // One decision feeds both the substrate and the JSON's distro field, and it is the setup rule's.
        string verb = File.ReadAllText(Path.Combine(SourceRoot(), "CfdWorkbench.Cli", "CfdRunVerb.cs"));
        Require(verb.Contains("distro ?? CfdSubstrateQualification.SetupDistro(new SetupFactStore())", StringComparison.Ordinal),
            "cfd-run's default distro comes from Solver setup's survey through the one rule");
        Require(!verb.Contains("DefaultDistro", StringComparison.Ordinal), "no fixed default distro name in cfd-run");
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private static string SourceRoot()
    {
        string dir = Path.Combine(Directory.GetCurrentDirectory(), "src");
        return Directory.Exists(dir) ? dir : throw new InvalidOperationException("run the harness from the repo root: " + dir);
    }
}
