using System.Text.RegularExpressions;
using CfdWorkbench.Analysis.CfdRun;
using CfdWorkbench.Analysis.SolverSetup;
using CfdWorkbench.Analysis.Studio;
using CfdWorkbench.Core;
using CfdWorkbench.Core.CfdRun;
using CfdWorkbench.Core.SolverSetup;
using static CfdWorkbench.Analysis.Tests.AnalysisChecks;

namespace CfdWorkbench.Analysis.Tests;

/// <summary>
/// The two setup refusals in their one place (<see cref="RunSetupRefusals"/>): a speed over the speed-over-viscosity limit (Ruling 342,
/// Ruling 343 item 3) and a runs folder OpenFOAM cannot name (Ruling 344). The surfaces' own checks are beside each surface.
/// </summary>
internal static class RunSetupRefusalsTests
{
    /// <summary>A distro no computer has, so a factory built here can never reach a solver (class REFUSAL-CHECK-REACHES-REAL-SOLVER).</summary>
    private const string NoSuchDistro = "cfdw-no-such-distro-t8";

    internal static void Run()
    {
        Check("SetupRefusal_SpeedOverViscosity_TheRuledCases_FromTheWaterTable", RuledCases);
        Check("SetupRefusal_RunsFolder_OpenFoamFileNameRule_NamesCharacterAndFolder", RunsFolderRule);
        Check("SetupRefusal_RunsFolder_FactoryRefusesBeforeTrimmingOrStaging", FactoryRefusesFirst);
        Check("RunsFolder_Chosen_IsTheFactoryRoot_RetentionThere_RefusedNeverRemembered", ChosenFolderIsTheRoot);
        Check("RunsFolder_ArmedHarness_NeverChangesTheRealRememberedFolder", ArmedHarnessNeverWritesTheRealFolder);
    }

    /// <summary>
    /// FR-117 (Ruling 344 item 5): a folder chosen in the app and remembered is the product's runs root: the factory stages there and
    /// Ruling 333 D6's retention trims there. A folder OpenFOAM cannot name is refused when chosen and is never remembered; an
    /// unreadable record falls back to the default and says so; Use the default folder forgets the choice.
    /// </summary>
    private static void ChosenFolderIsTheRoot()
    {
        if (!OperatingSystem.IsWindows()) return;   // Create refuses off Windows before it reads the root
        string root = Path.Combine(Path.GetTempPath(), "cfdw-runs-folder-" + Guid.NewGuid().ToString("N"));
        try
        {
            var setting = new RunsFolderSetting(Path.Combine(root, "app"));
            Equal(true, setting.Read() is { IsDefault: true, Problem: null } s && s.Folder == Path.Combine(root, "app", "cfd-runs"), "no choice: the default folder");

            string quoted = Path.Combine(root, "Jo's runs");
            string? refused = setting.Choose(quoted);
            Equal(RunSetupRefusals.RunsFolderRefusal(quoted, RunsFolderChoice.Chosen), refused, "a quoted folder is refused when chosen");
            Equal(false, File.Exists(setting.FilePath), "and nothing is remembered");
            Equal(RunsFolderSetting.RunsFolderNotFull, setting.Choose("relative\\runs"), "a folder without its full path is refused");

            string chosen = Path.Combine(root, "D runs");
            Equal<string?>(null, setting.Choose(chosen), "a plain folder is remembered");
            Equal(true, setting.Read() is { IsDefault: false } read && read.Folder == chosen, "it is read back: " + setting.Read().Folder);

            // An earlier run in the chosen folder that a keep-none policy trims: retention applies to the chosen root.
            // A run as the product writes it: the case under runs/<key>, with the wing it belongs to and a mesh.
            string earlier = Path.Combine(chosen, "20200101T000000Z-00000000", "runs", "key");
            Directory.CreateDirectory(Path.Combine(earlier, "constant", "cfdw"));
            File.WriteAllText(Path.Combine(earlier, StructuredCase.FoilPath), "wing-A");
            Directory.CreateDirectory(Path.Combine(earlier, "constant", "polyMesh"));
            File.WriteAllText(Path.Combine(earlier, "constant", "polyMesh", "points"), "x");
            var store = new SetupFactStore(Path.Combine(root, "setup"));
            store.Append(SetupFactEnvelope.ForSurvey(CfdSubstrateFactoryTests.Survey(true, new WslDistroInfo(NoSuchDistro, "Stopped", 2, false))));
            var factory = new LocalCfdRunSubstrateFactory(store, runsRoot: null, NoSuchDistro,
                retention: new CfdRetentionPolicy(KeepNewestPerWing: 0, CapBytes: 0, ActiveWithin: TimeSpan.Zero), runsFolder: setting);
            Equal(chosen, factory.RunsRoot, "the factory's root is the chosen folder");
            var choice = factory.Create();
            Equal(true, choice.Qualified, "it builds a run there");
            Equal(false, Directory.Exists(Path.Combine(earlier, "constant", "polyMesh")), "retention trimmed the earlier run in the chosen folder");
            Equal(1, Directory.GetFiles(chosen, "*-" + LocalCfdRunSubstrateFactory.RetentionNoteFile).Length, "and left its note there");
            Equal(false, Directory.Exists(setting.DefaultFolder), "the default folder is not touched");

            // A chosen root with a refused character (written by hand) is still refused at the run's start, by name.
            File.WriteAllText(setting.FilePath, "{\"schemaVersion\":1,\"folder\":" + System.Text.Json.JsonSerializer.Serialize(quoted) + "}");
            ContractError? atStart = null;
            try { factory.Create(); } catch (ContractError e) { atStart = e; }
            Equal(RunSetupRefusals.RunsFolderCode, atStart?.Code, "a hand-written refused folder is refused at the start");

            File.WriteAllText(setting.FilePath, "not json");
            Equal(true, setting.Read() is { IsDefault: true, Problem: not null }, "an unreadable record falls back to the default and says so");

            setting.UseDefault();
            Equal(true, setting.Read().IsDefault && !File.Exists(setting.FilePath), "Use the default folder forgets the choice");
            Equal(setting.DefaultFolder, factory.RunsRoot, "and the factory follows at once");
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>
    /// The Analysis harness is armed (<see cref="RealSolverGuard"/>), so the product's own setting refuses to change the real remembered
    /// folder. The folder given is one OpenFOAM refuses, so with the guard removed (red first) the call returns a refusal and writes nothing.
    /// </summary>
    private static void ArmedHarnessNeverWritesTheRealFolder()
    {
        Equal(true, RealSolverGuard.Armed, "the harness entry arms the guard");
        var real = new RunsFolderSetting(RunsFolderSetting.ProductAppRoot());
        bool existed = File.Exists(real.FilePath);
        ContractError? refused = null;
        try { real.Choose(@"C:\never'here"); } catch (ContractError e) { refused = e; }
        Equal(RunsFolderSetting.HarnessWriteCode, refused?.Code, "a write to the real remembered folder is refused in the harness");
        // Forgetting is checked only where there is nothing to forget, so a red-first run without the guard deletes nothing.
        if (!existed)
        {
            ContractError? forget = null;
            try { real.UseDefault(); } catch (ContractError e) { forget = e; }
            Equal(RunsFolderSetting.HarnessWriteCode, forget?.Code, "and so is forgetting it");
        }
        Equal(existed, File.Exists(real.FilePath), "the real record is as it was");
    }

    private static readonly Regex InternalCode = new(@"\b[A-Z]{2,}-\d", RegexOptions.CultureInvariant);

    private static WaterRecord Salt(double celsius) => WaterTable.At(celsius, OperatingPoints.SaltSalinityGPerKg);

    private static WaterRecord Fresh(double celsius) => WaterTable.At(celsius, 0);

    private static string? Knots(double knots, WaterRecord water) =>
        RunSetupRefusals.SpeedRefusal(knots * DisciplinePresets.KnotsToMps, water, SpeedUnit.Knots);

    /// <summary>Ruling 342 item 6's figures, computed here from the product's table, never typed in as the limit.</summary>
    private static void RuledCases()
    {
        double limit = RunSetupRefusals.SpeedOverViscosityLimit;
        Equal(true, Math.Abs(limit / 1.29909e7 - 1) < 1e-5, $"the limit is 1.29909e7 per metre: {limit:R}");
        Equal(30 * DisciplinePresets.KnotsToMps / Salt(15).Nu * 1.001, limit, "30 knots over the 15 C salt viscosity, times 1.001");

        string? def899b6 = Knots(25, Salt(25));
        Equal(true, def899b6 is not null, "25 kn in salt water at 25 C (run def899b6's point) is refused");
        Equal(true, def899b6!.Contains("too warm for the mesh", StringComparison.Ordinal) && def899b6.Contains("salt water at 25 °C", StringComparison.Ordinal)
            && def899b6.Contains("23.66 knots", StringComparison.Ordinal) && def899b6.Contains("25 knots", StringComparison.Ordinal),
            "it says the water is too warm and gives the fastest speed: " + def899b6);
        Equal(false, InternalCode.IsMatch(def899b6), "no internal code in the copy: " + def899b6);
        Equal(true, Knots(23.66, Salt(25)) is null && Knots(23.67, Salt(25)) is not null, "the speed it gives runs, and the next one up does not");

        Equal(true, Knots(25, Salt(22)) is null, "25 kn, salt, 22 C runs");
        Equal(true, Knots(25, Salt(23)) is not null, "25 kn, salt, 23 C is refused");
        Equal(true, Knots(25, Fresh(20)) is null, "25 kn, fresh, 20 C runs");
        Equal(true, Knots(25, Fresh(21)) is not null, "25 kn, fresh, 21 C is refused");
        Equal(true, Knots(30, Salt(15)) is null, "30 kn, salt, 15 C (the limit point itself) runs");
        string? fresh30 = Knots(30, Fresh(15));
        Equal(true, fresh30 is not null && fresh30.Contains("28.75 knots", StringComparison.Ordinal) && fresh30.Contains("fresh water at 15 °C", StringComparison.Ordinal),
            "30 kn, fresh, 15 C is refused, fastest 28.75 kn: " + fresh30);

        // The command line's unit: metres per second, as --speed takes it.
        string? mps = RunSetupRefusals.SpeedRefusal(25 * DisciplinePresets.KnotsToMps, Salt(25), SpeedUnit.MetresPerSecond);
        Equal(true, mps is not null && mps.Contains(" m/s", StringComparison.Ordinal) && !mps.Contains("knots", StringComparison.Ordinal), "in m/s: " + mps);
    }

    private static void RunsFolderRule()
    {
        Equal<char?>('\'', RunSetupRefusals.RefusedCharacter(@"D:\Projects\O'Brien\runs"), "an apostrophe (fileName::valid)");
        Equal<char?>('"', RunSetupRefusals.RefusedCharacter("runs\"x"), "a quotation mark");
        Equal<char?>('\t', RunSetupRefusals.RefusedCharacter("runs\tx"), "a tab is C-locale white space");
        Equal<char?>(null, RunSetupRefusals.RefusedCharacter(@"D:\Jane Doe\AppData\Local\CFD Workbench\cfd-runs"), "a space is admitted (allowSpaceInFileName 1)");
        Equal<char?>(RunSetupRefusals.RefusesNonAscii ? 'ë' : null, RunSetupRefusals.RefusedCharacter(@"C:\runs\Zoë"), "an accented letter, as the live start decided");

        string folder = Path.Combine(Path.GetTempPath(), "O'Brien runs");
        string? command = RunSetupRefusals.RunsFolderRefusal(folder, RunsFolderChoice.CfdRunCommand);
        Equal(true, command is not null && command.Contains(folder, StringComparison.Ordinal) && command.Contains("apostrophe (')", StringComparison.Ordinal)
            && command.Contains("--runs", StringComparison.Ordinal), "the command line's refusal names the folder, the character and --runs: " + command);
        string? product = RunSetupRefusals.RunsFolderRefusal(folder, RunsFolderChoice.ProductRoot);
        // FR-117 retires Ruling 345 item 5's interim text: the app now has the choice, so the refusal says where it is made.
        Equal(true, product is not null && product.Contains(folder, StringComparison.Ordinal) && product.Contains("apostrophe (')", StringComparison.Ordinal)
            && product.Contains("Change runs folder", StringComparison.Ordinal) && product.Contains("the Run area", StringComparison.Ordinal)
            && product.Contains("Studio's simulation setup", StringComparison.Ordinal) && !product.Contains("cannot change the runs folder yet", StringComparison.Ordinal),
            "the app's refusal says where the runs folder is changed in the app (FR-117): " + product);
        string? chosen = RunSetupRefusals.RunsFolderRefusal(folder, RunsFolderChoice.Chosen);
        Equal(true, chosen is not null && chosen.Contains(folder, StringComparison.Ordinal) && chosen.Contains("Choose a folder whose path has no such character", StringComparison.Ordinal),
            "a folder being chosen is refused by the character and the folder: " + chosen);
        Equal(false, InternalCode.IsMatch(command!) || InternalCode.IsMatch(product!) || InternalCode.IsMatch(chosen!), "no internal code in the copy");
        Equal<string?>(null, RunSetupRefusals.RunsFolderRefusal(Path.Combine(Path.GetTempPath(), "three spaces here"), RunsFolderChoice.CfdRunCommand), "spaces run");
    }

    /// <summary>A qualified factory under a refused root throws by name before retention trims and before a run folder is made.</summary>
    private static void FactoryRefusesFirst()
    {
        if (!OperatingSystem.IsWindows()) return;
        string root = Path.Combine(Path.GetTempPath(), "cfdw-refusal-" + Guid.NewGuid().ToString("N"));
        try
        {
            var store = new SetupFactStore(Path.Combine(root, "setup"));
            store.Append(SetupFactEnvelope.ForSurvey(CfdSubstrateFactoryTests.Survey(true, new WslDistroInfo(NoSuchDistro, "Stopped", 2, false))));
            string runs = Path.Combine(root, "O'Brien runs");
            // An earlier run that a keep-none policy would trim, so a refusal after retention would show as its absence.
            string earlier = Path.Combine(runs, "20200101T000000Z-00000000");
            Directory.CreateDirectory(earlier);
            File.WriteAllText(Path.Combine(earlier, "x.txt"), "x");
            var factory = new LocalCfdRunSubstrateFactory(store, runs, NoSuchDistro,
                retention: new CfdRetentionPolicy(KeepNewestPerWing: 0, CapBytes: 0, ActiveWithin: TimeSpan.Zero));
            ContractError? refused = null;
            try { factory.Create(); }
            catch (ContractError e) { refused = e; }
            Equal(RunSetupRefusals.RunsFolderCode, refused?.Code, "refused by name");
            Equal(true, refused!.Reason!.Contains(runs, StringComparison.Ordinal), "it names the folder: " + refused.Reason);
            Equal(1, Directory.GetFileSystemEntries(runs).Length, "nothing trimmed, nothing made");

            // The same factory under a root it can name still builds the substrate.
            var good = new LocalCfdRunSubstrateFactory(store, Path.Combine(root, "plain runs"), NoSuchDistro).Create();
            Equal(true, good.Qualified, "a plain root qualifies");
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }
}
