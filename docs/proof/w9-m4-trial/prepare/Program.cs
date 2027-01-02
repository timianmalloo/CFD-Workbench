using System.Globalization;

namespace W9M4Trial;

internal static class Program
{
    public static int Main(string[] args)
    {
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        try
        {
            string repoRoot = FindRepoRoot();
            if (args.Length == 0)
            {
                PrintUsage();
                return 2;
            }

            string cmd = args[0];
            if (cmd is "prepare" or "--prepare")
            {
                if (args.Length < 2) { PrintUsage(); return 2; }
                CasePreparer.Run(repoRoot, Path.GetFullPath(args[1]));
                return 0;
            }
            if (cmd is "judge" or "--judge")
            {
                if (args.Length < 2) { PrintUsage(); return 2; }
                TrialJudge.Judge(repoRoot, Path.GetFullPath(args[1]));
                return 0;
            }
            if (cmd is "self-test" or "--self-test")
            {
                TrialJudge.SelfTest(repoRoot);
                return 0;
            }

            // Default shorthand: `prepare <out-dir>`
            if (!cmd.StartsWith('-'))
            {
                CasePreparer.Run(repoRoot, Path.GetFullPath(cmd));
                return 0;
            }

            PrintUsage();
            return 2;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"ERROR: {ex.Message}");
            return 1;
        }
    }

    private static string FindRepoRoot()
    {
        foreach (string start in new[] { Environment.CurrentDirectory, AppContext.BaseDirectory })
        {
            var dir = new DirectoryInfo(start);
            while (dir is not null)
            {
                if (File.Exists(Path.Combine(dir.FullName, "src", "CfdWorkbench.Desktop", "Assets", "example.foil")))
                    return dir.FullName;
                dir = dir.Parent;
            }
        }
        throw new InvalidOperationException("Could not locate CFD-Workbench repository root (src/CfdWorkbench.Desktop/Assets/example.foil).");
    }

    private static void PrintUsage()
    {
        Console.Error.WriteLine("Usage:");
        Console.Error.WriteLine("  prepare prepare <out-dir>   Build blunt base STL, verify 0.40 +/- 0.02 mm gaps, emit S1/S2/S3 cases + hashes + diffs");
        Console.Error.WriteLine("  prepare judge <work-dir>    Evaluate S1/S2/S3 with MeshGateEvaluator v5 + PolyMeshProbe + surface distance -> rows.json & table.md");
        Console.Error.WriteLine("  prepare self-test           Verify judge turns red on planted bad mesh, unreadable log, missing measure, and cap kills");
    }
}
