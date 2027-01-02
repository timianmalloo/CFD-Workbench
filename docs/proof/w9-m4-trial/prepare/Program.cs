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
                var (trial, row, targetDir) = ParseArgs(args[1..], defaultTrial: 1);
                if (targetDir is null || row is not null) { PrintUsage(); return 2; }
                CasePreparer.Run(repoRoot, Path.GetFullPath(targetDir), trial ?? 1);
                return 0;
            }
            if (cmd is "judge" or "--judge")
            {
                var (trial, row, targetDir) = ParseArgs(args[1..], defaultTrial: null);
                if (targetDir is null) { PrintUsage(); return 2; }
                TrialJudge.Judge(repoRoot, Path.GetFullPath(targetDir), trial, row);
                return 0;
            }
            if (cmd is "verdict" or "--verdict")
            {
                var (trial, row, targetDir) = ParseArgs(args[1..], defaultTrial: CasePreparer.CfMeshTrial);
                if (targetDir is null || row is not null) { PrintUsage(); return 2; }
                TrialJudge.CombineRowVerdicts(Path.GetFullPath(targetDir), trial ?? CasePreparer.CfMeshTrial);
                return 0;
            }
            if (cmd is "dry-replay" or "--dry-replay")
            {
                var (trial, row, targetDir) = ParseArgs(args[1..], defaultTrial: CasePreparer.GmshTrial);
                if (targetDir is null || row is not null || (trial ?? CasePreparer.GmshTrial) != CasePreparer.GmshTrial)
                {
                    PrintUsage();
                    return 2;
                }
                CasePreparer.RunGmshDryReplay(Path.GetFullPath(targetDir));
                return 0;
            }
            if (cmd is "fix-gmsh-patches" or "--fix-gmsh-patches")
            {
                if (args.Length != 2) { PrintUsage(); return 2; }
                CasePreparer.FixAndVerifyGmshBoundary(Path.GetFullPath(args[1]));
                return 0;
            }
            if (cmd is "verify-boundary" or "--verify-boundary")
            {
                if (args.Length != 2) { PrintUsage(); return 2; }
                CasePreparer.VerifyOpenFoamBoundaryFile(Path.GetFullPath(args[1]), requireTypedGmshPatches: true);
                return 0;
            }
            if (cmd is "self-test" or "--self-test")
            {
                TrialJudge.SelfTest(repoRoot);
                return 0;
            }

            // Default shorthand: `prepare [--trial 1|2|cfmesh] <out-dir>`
            var (shorthandTrial, shorthandRow, shorthandDir) = ParseArgs(args, defaultTrial: 1);
            if (shorthandDir is not null && shorthandRow is null)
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

    private static (int? Trial, string? Row, string? Dir) ParseArgs(string[] rest, int? defaultTrial)
    {
        int? trial = defaultTrial;
        string? row = null;
        string? dir = null;
        for (int i = 0; i < rest.Length; i++)
        {
            string a = rest[i];
            if (a is "--trial" or "-t")
            {
                if (i + 1 >= rest.Length || !TryParseTrial(rest[++i], out int t))
                    throw new ArgumentException("Expected --trial 1, --trial 2, --trial cfmesh, or --trial gmsh.");
                trial = t;
            }
            else if (a.StartsWith("--trial=", StringComparison.Ordinal))
            {
                if (!TryParseTrial(a["--trial=".Length..], out int t))
                    throw new ArgumentException($"Invalid option '{a}'; expected --trial=1, --trial=2, --trial=cfmesh, or --trial=gmsh.");
                trial = t;
            }
            else if (a is "--row" or "-r")
            {
                if (i + 1 >= rest.Length || string.IsNullOrWhiteSpace(rest[i + 1]))
                    throw new ArgumentException("Expected row id after --row.");
                row = rest[++i].Trim();
            }
            else if (a.StartsWith("--row=", StringComparison.Ordinal))
            {
                row = a["--row=".Length..].Trim();
                if (row.Length == 0) throw new ArgumentException("Expected row id after --row=.");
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
        return (trial, row, dir);
    }

    private static bool TryParseTrial(string token, out int trial)
    {
        if (string.Equals(token, "cfmesh", StringComparison.OrdinalIgnoreCase))
        {
            trial = CasePreparer.CfMeshTrial;
            return true;
        }
        if (string.Equals(token, "gmsh", StringComparison.OrdinalIgnoreCase))
        {
            trial = CasePreparer.GmshTrial;
            return true;
        }
        if (int.TryParse(token, NumberStyles.None, CultureInfo.InvariantCulture, out int t) && t is 1 or 2 or CasePreparer.CfMeshTrial or CasePreparer.GmshTrial)
        {
            trial = t;
            return true;
        }
        trial = 0;
        return false;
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
        Console.Error.WriteLine("  prepare prepare [--trial 1|2|cfmesh|gmsh] <out-dir>            Build blunt base STL, verify 0.40 +/- 0.02 mm gaps, emit S1/S2/S3 (1), T1 (2), C1/C2 (cfmesh), or G1/G2 (gmsh)");
        Console.Error.WriteLine("  prepare dry-replay --trial gmsh <out-dir>                      Emit miniature 4-solid blunt dry-replay case (DRY) using the exact same Gmsh .geo writer");
        Console.Error.WriteLine("  prepare fix-gmsh-patches <case-dir>                            Parse constant/polyMesh/boundary, set wing=wall, symmetry=symmetry, farfield=patch, verify & copy to meta/boundary.txt");
        Console.Error.WriteLine("  prepare verify-boundary <case-dir>                             Parse constant/polyMesh/boundary (indent-independent) and verify wing/symmetry/farfield patches");
        Console.Error.WriteLine("  prepare judge [--trial 1|2|cfmesh|gmsh] [--row <id>] <dir>     Evaluate trial row(s) with MeshGateEvaluator v5 + PolyMeshProbe + low-layer map + worst places + surface distance -> rows.json & table.md");
        Console.Error.WriteLine("  prepare verdict [--trial cfmesh|gmsh] <work-dir>               Verify same commit & preparer hashes across split row artifacts and write joint rows.json & table.md");
        Console.Error.WriteLine("  prepare self-test                                              Verify prepare guards (T1, C1/C2, G1/G2, keywords, closure/winding, boundary parser, gate limits) and judge/verdict rules");
    }
}
