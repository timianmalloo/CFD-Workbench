using System.Text.RegularExpressions;
using CfdWorkbench.Analysis.CfdRun;
using CfdWorkbench.Analysis.SolverSetup;
using CfdWorkbench.Analysis.Studio;
using CfdWorkbench.Core;
using CfdWorkbench.Core.CfdRun;
using CfdWorkbench.Core.SolverSetup;
using CfdWorkbench.Core.Studio;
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
        Check("SetupRefusal_SpeedOverViscosity_AngleTermAbove3Degrees_Ruling351", AngleTerm);
        Check("SetupRefusal_SpeedOverViscosity_NegativeAngleSymmetric_FR136", NegativeAngleSymmetric);
        Check("SetupRefusal_CheckedWingEnvelope_WarmWaterBaseLive_Ruling372", WarmWaterBaseLive);
        Check("SetupRefusal_RunsFolder_OpenFoamFileNameRule_NamesCharacterAndFolder", RunsFolderRule);
        Check("SetupRefusal_RunsFolder_InsideACase_RefusedByName", InsideACaseRefused);
        Check("SetupRefusal_RunsFolder_BelowAStrayLog_AdmittedOrSaysWhatToDo", BelowAStrayLog);
        Check("SetupRefusal_RunsFolder_DollarAndTildeRefused_FR126", DollarAndTildeRefused);
        Check("SetupRefusal_RunsFolder_MissingChosenFolder_RefusedAtStartBeforeStaging_FR128", MissingChosenFolderAtStart);
        Check("SetupRefusal_RunsFolder_FactoryRefusesBeforeTrimmingOrStaging", FactoryRefusesFirst);
        Check("RunsFolder_Chosen_IsTheFactoryRoot_RetentionThere_RefusedNeverRemembered", ChosenFolderIsTheRoot);
        Check("RunsFolder_ArmedHarness_NeverChangesTheRealRememberedFolder", ArmedHarnessNeverWritesTheRealFolder);
        Check("RunsFolder_PlaceRule_UncDeviceWslNetworkAndDotDot_RefusedByName", PlaceRule);
        Check("RunsFolder_PlaceRule_WhenChosenOrRead_NeverRemembered_FallsBackToDefault", PlaceRuleWhenRead);
        Check("RunsFolder_PlaceRule_AtTheStart_BeforeRetentionOrARunFolder", PlaceRuleAtStart);
    }

    /// <summary>Security lens C1 on FR-117: paths off this computer's own drives, which the WSL path rule refuses only at staging.</summary>
    private static readonly string[] OffDrive = [@"\\server\share\runs", @"\\?\C:\runs", @"\\.\C:\runs", @"\\wsl$\Ubuntu\home\runs", @"\\wsl.localhost\Ubuntu\runs", @"C:\a\..\..\runs"];

    /// <summary>
    /// The place rule (a drive letter, no "..", not a network drive) refuses each such path by name for every surface's choice.
    /// </summary>
    private static void PlaceRule()
    {
        if (!OperatingSystem.IsWindows()) return;
        string root = Path.Combine(Path.GetTempPath(), "cfdw-place-" + Guid.NewGuid().ToString("N"));
        var driveTypeOf = RunSetupRefusals.DriveTypeOf;
        try
        {
            foreach (string folder in OffDrive)
                foreach (var choice in new[] { RunsFolderChoice.CfdRunCommand, RunsFolderChoice.Chosen, RunsFolderChoice.ProductRoot })
                {
                    string? refusal = RunSetupRefusals.RunsFolderRefusal(folder, choice);
                    Equal(true, refusal is not null && refusal.Contains("drive of this computer", StringComparison.Ordinal) && !InternalCode.IsMatch(refusal),
                        $"{folder} is refused ({choice}): {refusal}");
                }
            Equal<string?>(null, RunSetupRefusals.RunsFolderRefusal(Path.Combine(root, "plain"), RunsFolderChoice.Chosen), "positive control: a local folder is not refused");
            Equal<string?>(null, RunSetupRefusals.RunsFolderRefusal(@"runs\..\runs", RunsFolderChoice.CfdRunCommand), "a relative --runs is resolved first");
            RunSetupRefusals.DriveTypeOf = drive => drive.StartsWith("Q", StringComparison.OrdinalIgnoreCase) ? DriveType.Network : DriveType.Fixed;
            Equal(true, RunSetupRefusals.RunsFolderRefusal(@"Q:\runs", RunsFolderChoice.Chosen) is { } network && network.Contains("drive of this computer", StringComparison.Ordinal),
                "a mapped network drive is refused");
            Equal<string?>(null, RunSetupRefusals.RunsFolderRefusal(@"C:\runs", RunsFolderChoice.Chosen), "a fixed drive is not");
        }
        finally
        {
            RunSetupRefusals.DriveTypeOf = driveTypeOf;
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>
    /// A remembered record naming such a path (written by hand) is not used: Read falls back to the default and says why; Choose
    /// refuses it and remembers nothing.
    /// </summary>
    private static void PlaceRuleWhenRead()
    {
        if (!OperatingSystem.IsWindows()) return;
        string root = Path.Combine(Path.GetTempPath(), "cfdw-place-" + Guid.NewGuid().ToString("N"));
        var driveTypeOf = RunSetupRefusals.DriveTypeOf;
        try
        {
            var setting = new RunsFolderSetting(Path.Combine(root, "app"));
            foreach (string folder in OffDrive)
            {
                Equal(true, setting.Choose(folder) is { } refused && refused.Contains("drive of this computer", StringComparison.Ordinal), folder + " is refused when chosen");
                Equal(false, File.Exists(setting.FilePath), folder + " is not remembered");
                Directory.CreateDirectory(setting.AppRoot);
                File.WriteAllText(setting.FilePath, "{\"schemaVersion\":1,\"folder\":" + System.Text.Json.JsonSerializer.Serialize(folder) + "}");
                Equal(true, setting.Read() is { IsDefault: true, Problem: not null } s && s.Folder == setting.DefaultFolder, folder + " written by hand is not used when read");
                File.Delete(setting.FilePath);
            }
        }
        finally
        {
            RunSetupRefusals.DriveTypeOf = driveTypeOf;
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>
    /// At the run's start, before retention: a device path to a real local folder holding an earlier run a keep-none policy would
    /// trim. Without the rule, retention would trim through it and a run would be built there.
    /// </summary>
    private static void PlaceRuleAtStart()
    {
        if (!OperatingSystem.IsWindows()) return;
        string root = Path.Combine(Path.GetTempPath(), "cfdw-place-" + Guid.NewGuid().ToString("N"));
        var driveTypeOf = RunSetupRefusals.DriveTypeOf;
        try
        {
            string runs = Path.Combine(root, "device runs");
            string earlier = Path.Combine(runs, "20200101T000000Z-00000000", "runs", "key");
            Directory.CreateDirectory(Path.Combine(earlier, "constant", "cfdw"));
            File.WriteAllText(Path.Combine(earlier, StructuredCase.FoilPath), "wing-A");
            Directory.CreateDirectory(Path.Combine(earlier, "constant", "polyMesh"));
            File.WriteAllText(Path.Combine(earlier, "constant", "polyMesh", "points"), "x");
            var store = new SetupFactStore(Path.Combine(root, "setup"));
            store.Append(SetupFactEnvelope.ForSurvey(CfdSubstrateFactoryTests.Survey(true, new WslDistroInfo(NoSuchDistro, "Stopped", 2, false))));
            var factory = new LocalCfdRunSubstrateFactory(store, @"\\?\" + runs, NoSuchDistro,
                retention: new CfdRetentionPolicy(KeepNewestPerWing: 0, CapBytes: 0, ActiveWithin: TimeSpan.Zero));
            ContractError? atStart = null;
            try { factory.Create(); } catch (ContractError e) { atStart = e; }
            Equal(RunSetupRefusals.RunsFolderCode, atStart?.Code, "a device-path root is refused at the start");
            Equal(true, File.Exists(Path.Combine(earlier, "constant", "polyMesh", "points")) && Directory.GetFileSystemEntries(runs).Length == 1,
                "before retention trims and before a run folder is made");
        }
        finally
        {
            RunSetupRefusals.DriveTypeOf = driveTypeOf;
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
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

    private static string? Knots(double knots, WaterRecord water, double alphaDeg = 3.0, CheckedWingEnvelope? envelope = null) =>
        RunSetupRefusals.SpeedRefusal(knots * DisciplinePresets.KnotsToMps, water, SpeedUnit.Knots, alphaDeg, envelope);

    /// <summary>
    /// Historical Ruling 351 (explicit <see cref="CheckedWingEnvelope.InterimR351"/>): above 3° and up to 6° the limit is
    /// 1.29909e7 / 1.06 per metre; up to 3° it is unchanged; above 6° this rule does not refuse. The figures are FR-135's, from IttcWater.csv.
    /// </summary>
    private static void AngleTerm()
    {
        var interim = CheckedWingEnvelope.InterimR351;
        double limit = RunSetupRefusals.SpeedOverViscosityLimit;
        Equal(true, Math.Abs(RunSetupRefusals.SpeedOverViscosityLimitAt(6, interim) / 1.22556e7 - 1) < 1e-5, $"above 3 degrees the limit is 1.22556e7 per metre: {RunSetupRefusals.SpeedOverViscosityLimitAt(6, interim):R}");
        Equal(limit, RunSetupRefusals.SpeedOverViscosityLimitAt(3, interim), "at exactly 3 degrees the limit is the old one");

        // 1. Run ee4eb867's point (30 kn = 15.433333 m/s, 6 degrees, salt at 15 C) is refused.
        string? ee4eb867 = RunSetupRefusals.SpeedRefusal(15.433333, Salt(15), SpeedUnit.MetresPerSecond, 6, interim);
        Equal(true, ee4eb867 is not null, "run ee4eb867's point is refused");
        // 2. FR-084's passing run: 25 kn at 6 degrees, salt at 15 C.
        Equal(true, Knots(25, Salt(15), 6, interim) is null, "FR-084's 25 kn at 6 degrees, salt at 15 C is allowed");
        // 3. At exactly 3 degrees the old limit applies: 30.03 kn is the fastest.
        Equal(true, Knots(30, Salt(15), 3, interim) is null && Knots(30.02, Salt(15), 3, interim) is null && Knots(30.04, Salt(15), 3, interim) is not null,
            "at 3 degrees 30 kn runs, and the edge sits between 30.02 and 30.04");
        Equal(true, Knots(29, Salt(15), 3.01, interim) is not null && Knots(28.33, Salt(15), 3.01, interim) is null, "just above 3 degrees the new limit applies");
        // 4. Above 6 degrees this rule does not refuse: the old limit applies, with the old text.
        Equal(true, Knots(30, Salt(15), 10, interim) is null && Knots(29, Salt(15), 6.01, interim) is null, "above 6 degrees 30 kn is not refused by this rule");
        string? at10 = Knots(31, Salt(15), 10, interim);
        Equal(true, at10 is not null && at10.Contains("30.02 knots", StringComparison.Ordinal) && !at10.Contains("and 10°", StringComparison.Ordinal), "above 6 degrees the old limit still refuses, in COPY-1200's words: " + at10);

        // 5. The message: the fastest at this angle and, where true, that 3 degrees or less runs.
        string? at29 = Knots(29, Salt(15), 6, interim);
        Equal(true, at29 is not null && at29.Contains("28.33 knots", StringComparison.Ordinal) && at29.Contains("at 6°", StringComparison.Ordinal)
            && at29.EndsWith("At 3° or less, 29 knots runs.", StringComparison.Ordinal), "29 kn at 6 degrees names 28.33 kn and says 3 degrees or less runs: " + at29);
        string? at31 = Knots(31, Salt(15), 6, interim);
        Equal(true, at31 is not null && at31.Contains("28.33 knots", StringComparison.Ordinal) && !at31.Contains("At 3° or less", StringComparison.Ordinal),
            "31 kn at 6 degrees does not say 3 degrees or less runs: " + at31);
        Equal(true, Knots(28.33, Salt(15), 6, interim) is null && Knots(28.34, Salt(15), 6, interim) is not null, "the speed it gives runs, and the next one up does not");
        string? fresh = Knots(30, Fresh(15), 6, interim);
        Equal(true, fresh is not null && fresh.Contains("27.12 knots", StringComparison.Ordinal), "fresh at 15 C, above 3 degrees: 27.12 kn: " + fresh);
        Equal(false, InternalCode.IsMatch(at29!) || InternalCode.IsMatch(at31!), "no internal code in the copy");

        // 25 kn above 3 degrees is refused from 21 C in salt and from 19 C in fresh water.
        Equal(true, Knots(25, Salt(20), 6, interim) is null && Knots(25, Salt(21), 6, interim) is not null, "25 kn at 6 degrees: salt refused from 21 C");
        Equal(true, Knots(25, Fresh(18), 6, interim) is null && Knots(25, Fresh(19), 6, interim) is not null, "25 kn at 6 degrees: fresh refused from 19 C");

        // The override's note follows the same limit.
        Equal(true, RunSetupRefusals.BeyondLimitNote(15.433333, Salt(15), 6, interim) is not null && RunSetupRefusals.BeyondLimitNote(15.433333, Salt(15), 3, interim) is null,
            "a run past the limit is noted at 6 degrees and not at 3");
    }

    /// <summary>Historical FR-136 on <see cref="CheckedWingEnvelope.InterimR351"/>: the angle term reads |alphaDeg|, so negative angles such as -5° bind symmetrically.</summary>
    private static void NegativeAngleSymmetric()
    {
        var interim = CheckedWingEnvelope.InterimR351;
        Equal(RunSetupRefusals.SpeedOverViscosityLimitAt(5, interim), RunSetupRefusals.SpeedOverViscosityLimitAt(-5, interim), "-5° shares +5°'s limit");
        Equal(RunSetupRefusals.SpeedOverViscosityLimit, RunSetupRefusals.SpeedOverViscosityLimitAt(-3, interim), "-3° keeps the full limit");
        string? neg5Mps = RunSetupRefusals.SpeedRefusal(15.433333, Salt(15), SpeedUnit.MetresPerSecond, -5, interim);
        Equal(true, neg5Mps is not null && neg5Mps.Contains("14.57 m/s", StringComparison.Ordinal) && neg5Mps.Contains("and -5°", StringComparison.Ordinal),
            "-5° at ee4eb867's speed is refused with the angle-term message: " + neg5Mps);
        string? neg5Kn = Knots(29, Salt(15), -5, interim);
        Equal(true, neg5Kn is not null && neg5Kn.Contains("28.33 knots", StringComparison.Ordinal) && neg5Kn.Contains("at -5°", StringComparison.Ordinal)
            && neg5Kn.EndsWith("Between -3° and 3°, 29 knots runs.", StringComparison.Ordinal)
            && !InternalCode.IsMatch(neg5Kn), "-5° at 29 kn names 28.33 knots, -5°, and -3°..3° without internal codes: " + neg5Kn);
        string? neg5Over = Knots(31, Salt(15), -5, interim);
        Equal(true, neg5Over is not null && !neg5Over.Contains("Between -3° and 3°", StringComparison.Ordinal),
            "31 kn at -5° does not claim -3°..3° runs: " + neg5Over);
        Equal(true, Knots(30, Salt(15), -3, interim) is null && Knots(30, Salt(15), -6.01, interim) is null, "-3° and -6.01° keep the full limit symmetrically");
        Equal(true, RunSetupRefusals.BeyondLimitNote(15.433333, Salt(15), -5, interim) is not null && RunSetupRefusals.BeyondLimitNote(15.433333, Salt(15), -3, interim) is null,
            "BeyondLimitNote follows |alphaDeg|");
    }

    /// <summary>
    /// Ruling 372 live unlock: <see cref="RunSetupRefusals.ActiveEnvelope"/> is <see cref="CheckedWingEnvelope.WarmWaterBase"/>
    /// (8-25 kn, 18-24.5 C salt/fresh, -4..+10 deg, plus 25 kn 25 C salt +3 deg and 25 kn 15 C salt +10 deg).
    /// Points above MaxSpeedOverViscosity refuse with COPY-1554; angles outside [-4°, +10°] refuse with COPY-1555; --beyond-checked-limit stays active outside it.
    /// </summary>
    private static void WarmWaterBaseLive()
    {
        Equal(CheckedWingEnvelope.WarmWaterBase, RunSetupRefusals.ActiveEnvelope, "ActiveEnvelope is WarmWaterBase live under Ruling 372");
        Equal("WarmWaterBase", RunSetupRefusals.ActiveEnvelope.Name, "live envelope name");
        var live = RunSetupRefusals.ActiveEnvelope;
        Equal(8.0, live.MinBaseKnots, "min base knots");
        Equal(25.0, live.MaxBaseKnots, "max base knots");
        Equal(18.0, live.MinBaseWaterTempC, "min base temp");
        Equal(24.5, live.MaxBaseWaterTempC, "max base temp");
        Equal(-4.0, live.MinAlphaDeg, "min alpha");
        Equal(10.0, live.MaxAlphaDeg, "max alpha");

        // Every WarmWaterBase corner (8-25 kn, 18-24.5 C salt/fresh, -4..+10 deg) is admitted on the live default ActiveEnvelope with null refusal and null BeyondLimitNote.
        foreach (double knots in new[] { 8.0, 15.0, 25.0 })
            foreach (var water in new[] { Salt(18.0), Fresh(18.0), Salt(24.5), Fresh(24.5) })
                foreach (double alpha in new[] { -4.0, 0.0, 3.0, 6.0, 10.0 })
                {
                    double mps = knots * DisciplinePresets.KnotsToMps;
                    Equal<SetupRefusal?>(null, RunSetupRefusals.CheckAgainstEnvelope(mps, water, SpeedUnit.Knots, alpha),
                        $"live WarmWaterBase allows {knots} kn, {water.TemperatureC} C (S={water.SalinityGPerKg}), {alpha}°");
                    Equal<CfdRunStartNote?>(null, RunSetupRefusals.BeyondLimitNote(mps, water, alpha),
                        $"no BeyondLimitNote inside live WarmWaterBase at {knots} kn, {alpha}°");
                }

        // Ruling 372 named anchor corners: R1 (25 kn, 25 C salt, +3 deg) and a10k25 (25 kn, 15 C salt, +10 deg) are admitted live.
        foreach (var (label, water, alpha) in new[] { ("R1 (25 kn, 25 C salt, +3°)", Salt(25.0), 3.0), ("a10k25 (25 kn, 15 C salt, +10°)", Salt(15.0), 10.0) })
        {
            double mps = 25.0 * DisciplinePresets.KnotsToMps;
            Equal<SetupRefusal?>(null, RunSetupRefusals.CheckAgainstEnvelope(mps, water, SpeedUnit.Knots, alpha), $"live WarmWaterBase admits {label}");
            Equal<CfdRunStartNote?>(null, RunSetupRefusals.BeyondLimitNote(mps, water, alpha), $"no BeyondLimitNote for {label}");
        }

        // Above the WarmWaterBase speed-over-viscosity ceiling on live ActiveEnvelope: refused with COPY-1554, stated fastest runs, +0.01 refused, BeyondLimitNote applies.
        var tooFast = RunSetupRefusals.CheckAgainstEnvelope(26.0 * DisciplinePresets.KnotsToMps, Fresh(24.5), SpeedUnit.Knots, 10.0);
        Equal(RunSetupRefusals.SpeedCode, tooFast?.Code, "26 kn fresh 24.5 C refused live");
        Equal(true, tooFast!.Message.Contains("checked envelope", StringComparison.Ordinal) && tooFast.Message.Contains("25.02 knots", StringComparison.Ordinal)
            && !InternalCode.IsMatch(tooFast.Message) && StudioNarrativeBuilder.IsCopyClean(tooFast.Message, out _),
            "COPY-1554 clean plain-words speed refusal: " + tooFast.Message);
        Equal<SetupRefusal?>(null, RunSetupRefusals.CheckAgainstEnvelope(25.02 * DisciplinePresets.KnotsToMps, Fresh(24.5), SpeedUnit.Knots, 10.0),
            "stated fastest speed (25.02 knots) runs");
        Equal(true, RunSetupRefusals.CheckAgainstEnvelope(25.03 * DisciplinePresets.KnotsToMps, Fresh(24.5), SpeedUnit.Knots, 10.0) is not null,
            "next hundredth knot up (25.03 knots) is refused");

        var tooWarm = RunSetupRefusals.CheckAgainstEnvelope(25.0 * DisciplinePresets.KnotsToMps, Fresh(25.0), SpeedUnit.Knots, 3.0);
        Equal(RunSetupRefusals.SpeedCode, tooWarm?.Code, "25 kn fresh 25 C refused live");
        Equal(true, tooWarm!.Message.Contains("24.74 knots", StringComparison.Ordinal) && tooWarm.Message.Contains("fresh water at 25 °C", StringComparison.Ordinal),
            "COPY-1554 fresh 25 C fastest speed in knots: " + tooWarm.Message);
        Equal<SetupRefusal?>(null, RunSetupRefusals.CheckAgainstEnvelope(24.74 * DisciplinePresets.KnotsToMps, Fresh(25.0), SpeedUnit.Knots, 3.0),
            "stated fastest speed at 25 C fresh (24.74 knots) runs");
        Equal(true, RunSetupRefusals.CheckAgainstEnvelope(24.75 * DisciplinePresets.KnotsToMps, Fresh(25.0), SpeedUnit.Knots, 3.0) is not null,
            "24.75 knots at 25 C fresh is refused");
        var tooWarmMps = RunSetupRefusals.CheckAgainstEnvelope(25.0 * DisciplinePresets.KnotsToMps, Fresh(25.0), SpeedUnit.MetresPerSecond, 3.0);
        Equal(true, tooWarmMps is { Code: RunSetupRefusals.SpeedCode } && tooWarmMps.Message.Contains("12.72 m/s", StringComparison.Ordinal),
            "COPY-1554 fresh 25 C fastest speed in m/s: " + tooWarmMps?.Message);
        Equal<SetupRefusal?>(null, RunSetupRefusals.CheckAgainstEnvelope(12.72, Fresh(25.0), SpeedUnit.MetresPerSecond, 3.0), "12.72 m/s runs");
        Equal(true, RunSetupRefusals.CheckAgainstEnvelope(12.73, Fresh(25.0), SpeedUnit.MetresPerSecond, 3.0) is not null, "12.73 m/s is refused");
        Equal(RunSetupRefusals.BeyondLimitCode, RunSetupRefusals.BeyondLimitNote(25.0 * DisciplinePresets.KnotsToMps, Fresh(25.0), 3.0)?.Code,
            "--beyond-checked-limit note retained outside WarmWaterBase speed limit");

        // Outside [-4°, +10°] on live ActiveEnvelope: refused with COPY-1555 and BeyondLimitNote retained.
        foreach (double badAlpha in new[] { -4.1, -5.0, 10.1, 12.0 })
        {
            var angleRefused = RunSetupRefusals.CheckAgainstEnvelope(15.0 * DisciplinePresets.KnotsToMps, Salt(20.0), SpeedUnit.Knots, badAlpha);
            Equal(RunSetupRefusals.SpeedCode, angleRefused?.Code, $"angle {badAlpha}° refused live");
            Equal(true, angleRefused!.Message.Contains("-4° to 10°", StringComparison.Ordinal) && !InternalCode.IsMatch(angleRefused.Message)
                && StudioNarrativeBuilder.IsCopyClean(angleRefused.Message, out _),
                $"COPY-1555 clean angle refusal for {badAlpha}°: " + angleRefused.Message);
            Equal(RunSetupRefusals.BeyondLimitCode, RunSetupRefusals.BeyondLimitNote(15.0 * DisciplinePresets.KnotsToMps, Salt(20.0), badAlpha)?.Code,
                $"--beyond-checked-limit note retained outside WarmWaterBase angle {badAlpha}°");
        }
    }

    /// <summary>FR-126: $ and ~ are refused in runs-folder paths with their own code (CFD-SETUP-RUNS-FOLDER-EXPANSION) before staging.</summary>
    private static void DollarAndTildeRefused()
    {
        Equal<char?>('$', RunSetupRefusals.RefusedCharacter(@"C:\runs\$HOME\wing"), "$ is refused");
        Equal<char?>('~', RunSetupRefusals.RefusedCharacter(@"C:\runs\~user\wing"), "~ is refused");
        Equal<char?>('$', RunSetupRefusals.ExpansionCharacter(@"C:\runs\$HOME\wing"), "ExpansionCharacter finds $");
        Equal<char?>('~', RunSetupRefusals.ExpansionCharacter(@"C:\runs\~user\wing"), "ExpansionCharacter finds ~");
        Equal(true, RunSetupRefusals.IsRunsFolderCode(RunSetupRefusals.RunsFolderExpansionCode), "IsRunsFolderCode recognizes expansion code");
        string root = Path.Combine(Path.GetTempPath(), "cfdw-fr126-" + Guid.NewGuid().ToString("N"));
        try
        {
            var setting = new RunsFolderSetting(Path.Combine(root, "app"));
            var store = new SetupFactStore(Path.Combine(root, "setup"));
            store.Append(SetupFactEnvelope.ForSurvey(CfdSubstrateFactoryTests.Survey(true, new WslDistroInfo(NoSuchDistro, "Stopped", 2, false))));
            foreach (var (name, chName) in new[] { ("runs$var", "dollar sign ($)"), ("runs~home", "tilde (~)") })
            {
                string folder = Path.Combine(root, name);
                foreach (var choice in new[] { RunsFolderChoice.CfdRunCommand, RunsFolderChoice.Chosen, RunsFolderChoice.ProductRoot })
                {
                    var result = RunSetupRefusals.CheckRunsFolder(folder, choice);
                    Equal(RunSetupRefusals.RunsFolderExpansionCode, result?.Code, $"{name} has its own refusal code ({choice})");
                    Equal(true, result!.Message.Contains(folder, StringComparison.Ordinal) && result.Message.Contains(chName, StringComparison.Ordinal)
                        && result.Message.Contains("expand", StringComparison.Ordinal) && !InternalCode.IsMatch(result.Message),
                        $"{name} plain-words refusal ({choice}): {result.Message}");
                }
                Equal(true, setting.Choose(folder) is not null && !File.Exists(setting.FilePath), $"{name} refused when chosen and not remembered");

                if (OperatingSystem.IsWindows())
                {
                    var factory = new LocalCfdRunSubstrateFactory(store, folder, NoSuchDistro,
                        retention: new CfdRetentionPolicy(KeepNewestPerWing: 0, CapBytes: 0, ActiveWithin: TimeSpan.Zero));
                    ContractError? atStart = null;
                    try { factory.Create(); } catch (ContractError e) { atStart = e; }
                    Equal(RunSetupRefusals.RunsFolderExpansionCode, atStart?.Code, $"{name} refused at factory start with expansion code");
                    Equal(false, Directory.Exists(folder), $"{name} nothing staged on disk");
                }
            }
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>FR-128: a chosen runs folder that was removed from disk is refused at run start with RunsFolderMissingCode before staging.</summary>
    private static void MissingChosenFolderAtStart()
    {
        if (!OperatingSystem.IsWindows()) return;
        string root = Path.Combine(Path.GetTempPath(), "cfdw-fr128-" + Guid.NewGuid().ToString("N"));
        try
        {
            var setting = new RunsFolderSetting(Path.Combine(root, "app"));
            string chosen = Path.Combine(root, "chosen-runs");
            Directory.CreateDirectory(chosen);
            Equal<string?>(null, setting.Choose(chosen), "existing folder is remembered");

            var store = new SetupFactStore(Path.Combine(root, "setup"));
            store.Append(SetupFactEnvelope.ForSurvey(CfdSubstrateFactoryTests.Survey(true, new WslDistroInfo(NoSuchDistro, "Stopped", 2, false))));
            var factory = new LocalCfdRunSubstrateFactory(store, runsRoot: null, NoSuchDistro, runsFolder: setting);
            Equal(true, factory.Create().Qualified, "run starts while the chosen folder exists");

            Directory.Delete(chosen, recursive: true);
            Equal(false, Directory.Exists(chosen), "chosen folder removed from disk");
            ContractError? missing = null;
            try { factory.Create(); } catch (ContractError e) { missing = e; }
            Equal(RunSetupRefusals.RunsFolderMissingCode, missing?.Code, "removed chosen folder refused with RunsFolderMissingCode");
            Equal(true, RunSetupRefusals.IsRunsFolderCode(missing?.Code), "IsRunsFolderCode recognizes missing code");
            Equal(true, missing!.Reason is { Length: > 0 } && missing.Reason.Contains(chosen, StringComparison.Ordinal)
                && missing.Reason.Contains("no longer on this computer", StringComparison.Ordinal) && !InternalCode.IsMatch(missing.Reason),
                "plain-words refusal names the folder with no internal code: " + missing.Reason);
            Equal(false, Directory.Exists(chosen), "removed chosen folder is not recreated before staging");

            // Default folder still works even when not yet created on disk.
            setting.UseDefault();
            Equal(false, Directory.Exists(setting.DefaultFolder), "default folder does not exist yet");
            Equal(true, factory.Create().Qualified, "default folder is allowed even before first creation");
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>Historical Ruling 342 item 6's figures on explicit <see cref="CheckedWingEnvelope.InterimR351"/>, computed from the product's table.</summary>
    private static void RuledCases()
    {
        var interim = CheckedWingEnvelope.InterimR351;
        double limit = RunSetupRefusals.SpeedOverViscosityLimit;
        Equal(true, Math.Abs(limit / 1.29909e7 - 1) < 1e-5, $"the limit is 1.29909e7 per metre: {limit:R}");
        Equal(30 * DisciplinePresets.KnotsToMps / Salt(15).Nu * 1.001, limit, "30 knots over the 15 C salt viscosity, times 1.001");

        string? def899b6 = Knots(25, Salt(25), 3.0, interim);
        Equal(true, def899b6 is not null, "25 kn in salt water at 25 C (run def899b6's point) is refused");
        Equal(true, def899b6!.Contains("too warm for the mesh", StringComparison.Ordinal) && def899b6.Contains("salt water at 25 °C", StringComparison.Ordinal)
            && def899b6.Contains("23.66 knots", StringComparison.Ordinal) && def899b6.Contains("25 knots", StringComparison.Ordinal),
            "it says the water is too warm and gives the fastest speed: " + def899b6);
        Equal(false, InternalCode.IsMatch(def899b6), "no internal code in the copy: " + def899b6);
        Equal(true, Knots(23.66, Salt(25), 3.0, interim) is null && Knots(23.67, Salt(25), 3.0, interim) is not null, "the speed it gives runs, and the next one up does not");

        Equal(true, Knots(25, Salt(22), 3.0, interim) is null, "25 kn, salt, 22 C runs");
        Equal(true, Knots(25, Salt(23), 3.0, interim) is not null, "25 kn, salt, 23 C is refused");
        Equal(true, Knots(25, Fresh(20), 3.0, interim) is null, "25 kn, fresh, 20 C runs");
        Equal(true, Knots(25, Fresh(21), 3.0, interim) is not null, "25 kn, fresh, 21 C is refused");
        Equal(true, Knots(30, Salt(15), 3.0, interim) is null, "30 kn, salt, 15 C (the limit point itself) runs");
        string? fresh30 = Knots(30, Fresh(15), 3.0, interim);
        Equal(true, fresh30 is not null && fresh30.Contains("28.75 knots", StringComparison.Ordinal) && fresh30.Contains("fresh water at 15 °C", StringComparison.Ordinal),
            "30 kn, fresh, 15 C is refused, fastest 28.75 kn: " + fresh30);

        // The command line's unit: metres per second, as --speed takes it.
        string? mps = RunSetupRefusals.SpeedRefusal(25 * DisciplinePresets.KnotsToMps, Salt(25), SpeedUnit.MetresPerSecond, 3.0, interim);
        Equal(true, mps is not null && mps.Contains(" m/s", StringComparison.Ordinal) && !mps.Contains("knots", StringComparison.Ordinal), "in m/s: " + mps);
    }

    /// <summary>
    /// Retention removes the ranks, times and mesh of an old case whole, so a runs folder inside a case could go with them, and its runs are not all
    /// seen from the root above. A case is known by its run log or its controlDict; the folder need not exist yet.
    /// </summary>
    private static void InsideACaseRefused()
    {
        string root = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "cfdw-runs-in-case-" + Guid.NewGuid().ToString("N"))).FullName;
        try
        {
            var wrong = new List<string>();
            foreach (string mark in new[] { "cfdw-run-log.jsonl", "system/controlDict" })
            {
                string solved = Path.Combine(root, mark[..4], "runs", "key-a"), marker = Path.Combine(solved, mark);
                Directory.CreateDirectory(Path.GetDirectoryName(marker)!);
                if (mark == CfdRunLog.FileName)
                    using (var hold = CfdRunLogHold.Create(solved)) hold.Started(Guid.NewGuid().ToString("D"), DateTimeOffset.UtcNow, "key-a", "h", "h", "a", "h", "d", null);
                else File.WriteAllText(marker, "");
                foreach (string part in new[] { "", "processor0", "constant", "system", "500", "postProcessing", "processor3/my/own runs" })
                    foreach (var choice in new[] { RunsFolderChoice.CfdRunCommand, RunsFolderChoice.Chosen, RunsFolderChoice.ProductRoot })
                    {
                        var refusal = RunSetupRefusals.CheckRunsFolder(Path.Combine(solved, part), choice);
                        if (refusal?.Code != RunSetupRefusals.RunsFolderCode || !refusal.Message.Contains("inside the case folder " + solved + ", which holds " + mark, StringComparison.Ordinal) || refusal.Message.Contains("Look at that file", StringComparison.Ordinal)) wrong.Add($"{mark}, '{part}', {choice}: {refusal?.Message ?? "admitted"}");
                    }
                foreach (string beside in new[] { "..", "../..", "../key-b" })
                    if (RunSetupRefusals.CheckRunsFolder(Path.GetFullPath(Path.Combine(solved, beside)), RunsFolderChoice.Chosen) is { } refused) wrong.Add($"{mark}, '{beside}' is outside the case: {refused.Message}");
                if (Directory.Exists(Path.Combine(solved, "processor0"))) wrong.Add("the check made a folder");
            }
            Equal("", string.Join(" | ", wrong), "runs folders inside a case");
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    /// <summary>
    /// A log in a high folder is over every runs folder below it. One in which no run ever started makes no case, so it locks nobody out. One that has
    /// bytes and cannot be read may be a case's: refused, and the words say what a person can do with the file.
    /// </summary>
    private static void BelowAStrayLog()
    {
        string high = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "cfdw-stray-log-" + Guid.NewGuid().ToString("N"))).FullName, log = CfdRunLog.PathOf(high), runs = Path.Combine(high, "mine", "runs");
        const string started = "{\"schemaVersion\":1,\"event\":\"started\",\"runId\":\"";
        try
        {
            var wrong = new List<string>();
            void Is(string what, string expected, string text)
            {
                File.WriteAllText(log, text);
                foreach (var choice in new[] { RunsFolderChoice.CfdRunCommand, RunsFolderChoice.Chosen, RunsFolderChoice.ProductRoot })
                {
                    string answer = RunSetupRefusals.CheckRunsFolder(runs, choice)?.Message ?? "admitted";
                    if (expected == "admitted" ? answer != expected : !(answer.Contains(high + ", which holds cfdw-run-log.jsonl", StringComparison.Ordinal) && answer.Contains(expected, StringComparison.Ordinal))) wrong.Add($"{what}, {choice}: {answer}");
                }
            }
            const string look = "Look at that file: if no run belongs to it, move or remove it and try again.";
            Is("an empty log", "admitted", "");
            Is("a first start line that was cut off", "admitted", started + "ab");
            Is("a first start line that was cut off before its event", "admitted", "{\"sche");
            Is("a first line that was cut off and is no start line", look, started.Replace("started", "closed", StringComparison.Ordinal) + "ab");
            Is("a damaged log with a start line", look, started + "ab\"}\nhello\n");
            Is("a line that is not one", look, "hello\n");
            Is("zero bytes", look, "\0\0\0\0");
            Is("the last line of a run whose start line is gone", look, started.Replace("started", "closed", StringComparison.Ordinal) + Guid.NewGuid().ToString("D") + "\",\"atUtc\":\"2026-12-30T14:02:00Z\"}\n");
            Is("a later version", look, "{\"schemaVersion\":2}\n");
            using (new FileStream(log, FileMode.Open, FileAccess.Read, FileShare.None))
                if (RunSetupRefusals.CheckRunsFolder(runs, RunsFolderChoice.Chosen)?.Message.Contains(look, StringComparison.Ordinal) != true) wrong.Add("a log that another program keeps closed is not refused with the words");
            // No access: Windows refuses to open a folder as a file, as it does a file that the person may not read.
            File.Delete(log);
            Directory.CreateDirectory(log);
            if (RunSetupRefusals.CheckRunsFolder(runs, RunsFolderChoice.Chosen)?.Message.Contains(look, StringComparison.Ordinal) != true) wrong.Add("a log without access is not refused with the words");
            Directory.Delete(log);
            // With a controlDict beside it the folder is a case, whatever its log says.
            File.WriteAllText(log, "");
            Directory.CreateDirectory(Path.Combine(high, "system"));
            File.WriteAllText(Path.Combine(high, "system", "controlDict"), "");
            if (RunSetupRefusals.CheckRunsFolder(runs, RunsFolderChoice.Chosen)?.Message.Contains("which holds system/controlDict", StringComparison.Ordinal) != true) wrong.Add("an empty log beside a controlDict");
            Equal("", string.Join(" | ", wrong), "runs folders below a stray log");
        }
        finally { Directory.Delete(high, recursive: true); }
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
