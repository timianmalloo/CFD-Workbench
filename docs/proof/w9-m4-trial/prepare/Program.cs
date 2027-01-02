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
                var (trial, targetDir) = ParseTrialAndDir(args[1..], defaultTrial: 1);
                if (targetDir is null) { PrintUsage(); return 2; }
                CasePreparer.Run(repoRoot, Path.GetFullPath(targetDir), trial ?? 1);
                return 0;
            }
            if (cmd is "judge" or "--judge")
            {
                var (trial, targetDir) = ParseTrialAndDir(args[1..], defaultTrial: null);
                if (targetDir is null) { PrintUsage(); return 2; }
                TrialJudge.Judge(repoRoot, Path.GetFullPath(targetDir), trial);
                return 0;
            }
            if (cmd is "self-test" or "--self-test")
            {
                TrialJudge.SelfTest(repoRoot);
                return 0;
            }

            // Default shorthand: `prepare [--trial 1|2] <out-dir>`
            var (shorthandTrial, shorthandDir) = ParseTrialAndDir(args, defaultTrial: 1);
            if (shorthandDir is not null)
            {
                CasePreparer.Run(repoRoot, Path.GetFullPath(shorthandDir), shorthandTrial ?? 1);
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

    private static (int? Trial, string? Dir) ParseTrialAndDir(string[] rest, int? defaultTrial)
    {
        int? trial = defaultTrial;
        string? dir = null;
        for (int i = 0; i < rest.Length; i++)
        {
            string a = rest[i];
            if (a is "--trial" or "-t")
            {
                if (i + 1 >= rest.Length || !int.TryParse(rest[++i], NumberStyles.None, CultureInfo.InvariantCulture, out int t) || t is not (1 or 2))
                    throw new ArgumentException("Expected --trial 1 or --trial 2.");
                trial = t;
            }
            else if (a.StartsWith("--trial=", StringComparison.Ordinal))
            {
                if (!int.TryParse(a["--trial=".Length..], NumberStyles.None, CultureInfo.InvariantCulture, out int t) || t is not (1 or 2))
                    throw new ArgumentException($"Invalid option '{a}'; expected --trial=1 or --trial=2.");
                trial = t;
            }
            else if (a.StartsWith('-'))
            {
                throw new ArgumentException($"Unknown option '{a}'.");
            }
            else if (dir is null)
            {
                dir = a;
            }
            else
            {
                throw new ArgumentException($"Unexpected extra argument '{a}'.");
            }
        }
        return (trial, dir);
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
        Console.Error.WriteLine("  prepare prepare [--trial 1|2] <out-dir>   Build blunt base STL, verify 0.40 +/- 0.02 mm gaps, emit S1/S2/S3 (trial 1) or T1 (trial 2) + hashes + diffs");
        Console.Error.WriteLine("  prepare judge [--trial 1|2] <work-dir>    Evaluate trial rows with MeshGateEvaluator v5 + PolyMeshProbe + low-layer map + surface distance -> rows.json & table.md");
        Console.Error.WriteLine("  prepare self-test                         Verify prepare T1 diff guard and judge red words + low-layer localization");
    }
}
