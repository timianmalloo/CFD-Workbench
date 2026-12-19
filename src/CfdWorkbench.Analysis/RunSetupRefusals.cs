using System.Globalization;
using CfdWorkbench.Analysis.Studio;
using CfdWorkbench.Core;

namespace CfdWorkbench.Analysis;

/// <summary>The unit a surface takes a speed in: its refusal gives the fastest speed in the unit the person typed.</summary>
public sealed record SpeedUnit(string Name, double PerMetrePerSecond)
{
    /// <summary>Studio's unit, at <see cref="DisciplinePresets.KnotsToMps"/> (the conversion Studio's speed rule uses).</summary>
    public static SpeedUnit Knots { get; } = new("knots", 1.0 / DisciplinePresets.KnotsToMps);

    /// <summary><c>cfd-run run --speed</c>'s unit, and the Run area's in metric units.</summary>
    public static SpeedUnit MetresPerSecond { get; } = new("m/s", 1.0);
}

/// <summary>Where the person on a surface chooses the folder runs are kept: the refusal says how to choose another one there.</summary>
public enum RunsFolderChoice
{
    /// <summary><c>cfd-run run --runs &lt;dir&gt;</c>: the folder is named on the command line.</summary>
    CfdRunCommand,

    /// <summary>The product runs root: Studio, the Run area and the guided check. It is the folder chosen in the app
    /// (<see cref="RunsFolderSetting"/>, FR-117), else <see cref="CfdRun.LocalCfdRunSubstrateFactory.DefaultRunsRoot"/> in the user folder.</summary>
    ProductRoot,

    /// <summary>A folder the person is choosing in the app, checked when chosen: it is not remembered when refused.</summary>
    Chosen
}

/// <summary>A named setup refusal: its stable contract code and its plain-words message for the user.</summary>
public sealed record SetupRefusal(string Code, string Message);

/// <summary>
/// A checked 3D wing operating envelope against which setup refusals evaluate a point before staging (Rulings 342, 351, 358, 362).
/// <see cref="InterimR351"/> stays active on every live surface until Wave-2 measured runs finish and an explicit owner ruling unlocks
/// <see cref="WarmWaterBase"/>.
/// </summary>
public sealed record CheckedWingEnvelope
{
    public required string Name { get; init; }

    /// <summary>Highest speed over kinematic viscosity, per metre, within <see cref="FullLimitAlphaDeg"/> (or the whole angle band when <see cref="AngleLimitFactor"/> is 1).</summary>
    public required double MaxSpeedOverViscosity { get; init; }

    /// <summary>Highest angle size (degrees) where <see cref="MaxSpeedOverViscosity"/> holds without <see cref="AngleLimitFactor"/>.</summary>
    public required double FullLimitAlphaDeg { get; init; }

    /// <summary>Highest angle size (degrees) where <see cref="AngleLimitFactor"/> applies.</summary>
    public required double MaxAngleTermAlphaDeg { get; init; }

    /// <summary>Divisor applied to <see cref="MaxSpeedOverViscosity"/> for <c>|alpha|</c> in (<see cref="FullLimitAlphaDeg"/>, <see cref="MaxAngleTermAlphaDeg"/>].</summary>
    public required double AngleLimitFactor { get; init; }

    /// <summary>Optional inclusive angle bounds (degrees) enforced by the envelope (null in <see cref="InterimR351"/>; [-4°, +10°] in <see cref="WarmWaterBase"/>).</summary>
    public double? MinAlphaDeg { get; init; }
    public double? MaxAlphaDeg { get; init; }

    /// <summary>Target base speed range (knots) and warm-water temperature range (°C) for documentation and envelope checks.</summary>
    public double? MinBaseKnots { get; init; }
    public double? MaxBaseKnots { get; init; }
    public double? MinBaseWaterTempC { get; init; }
    public double? MaxBaseWaterTempC { get; init; }

    /// <summary>True when this envelope enforces explicit angle bounds rather than the interim 3°–6° angle-factor rule.</summary>
    public bool EnforcesAngleBounds => MinAlphaDeg.HasValue || MaxAlphaDeg.HasValue;

    /// <summary>Highest speed over kinematic viscosity, per metre, allowed at <paramref name="alphaDeg"/> (symmetric in <c>|alphaDeg|</c>, FR-136).</summary>
    public double SpeedOverViscosityLimitAt(double alphaDeg)
    {
        double angleSize = Math.Abs(alphaDeg);
        return AngleLimitFactor > 1.0 && angleSize > FullLimitAlphaDeg && angleSize <= MaxAngleTermAlphaDeg
            ? MaxSpeedOverViscosity / AngleLimitFactor
            : MaxSpeedOverViscosity;
    }

    /// <summary>Whether <paramref name="alphaDeg"/> lies outside this envelope's checked angle bounds (always false when bounds are null).</summary>
    public bool AngleOutsideBounds(double alphaDeg) =>
        (MinAlphaDeg is { } min && alphaDeg < min) || (MaxAlphaDeg is { } max && alphaDeg > max);

    /// <summary>
    /// The live Ruling 342 / Ruling 351 / FR-136 envelope: 30 kn in salt water at 15 °C (× 1.001) up to |α| ≤ 3°, divided by 1.06 for
    /// 3° &lt; |α| ≤ 6°, and unrefused by the angle term above 6° (noted in <see cref="StudioSolvePlan.CheckedOn"/>).
    /// </summary>
    public static CheckedWingEnvelope InterimR351 => new()
    {
        Name = "InterimR351",
        MaxSpeedOverViscosity = RunSetupRefusals.SpeedOverViscosityLimit,
        FullLimitAlphaDeg = RunSetupRefusals.FullLimitAlphaDeg,
        MaxAngleTermAlphaDeg = StudioSolvePlan.MaxMeasuredThinCellAlphaDeg,
        AngleLimitFactor = RunSetupRefusals.AngleLimitFactor,
    };

    /// <summary>
    /// Pre-staged FR-160 warm-water base envelope (Ruling 358 §1, Ruling 362 §1): 8–25 kn, 18–24.5 °C salt or fresh water, -4°..+10°
    /// (worst unit-Reynolds corner: 25 kn in fresh water at 24.5 °C, derived from <c>IttcWater.csv</c> times <see cref="RunSetupRefusals.Margin"/>).
    /// Exposed for direct unit testing only; NOT active on live product surfaces until Wave-2 measured runs pass and an owner ruling unlocks it.
    /// </summary>
    public static CheckedWingEnvelope WarmWaterBase => new()
    {
        Name = "WarmWaterBase",
        MaxSpeedOverViscosity = StudioSolvePlan.MaxPlainKnots * DisciplinePresets.KnotsToMps / WaterTable.At(24.5, 0.0).Nu * RunSetupRefusals.Margin,
        FullLimitAlphaDeg = StudioSolvePlan.MaxHoldAlphaDeg,
        MaxAngleTermAlphaDeg = StudioSolvePlan.MaxHoldAlphaDeg,
        AngleLimitFactor = 1.0,
        MinAlphaDeg = StudioSolvePlan.MinHoldAlphaDeg,
        MaxAlphaDeg = StudioSolvePlan.MaxHoldAlphaDeg,
        MinBaseKnots = StudioSolvePlan.MinTargetKnots,
        MaxBaseKnots = StudioSolvePlan.MaxPlainKnots,
        MinBaseWaterTempC = 18.0,
        MaxBaseWaterTempC = 24.5,
    };
}

/// <summary>
/// The setup refusals a run gets before anything is staged, from this one place for every surface that starts a run
/// (Studio <c>/solve</c> in the window and on the command line, the Run area, <c>cfd-run run</c>):
/// a speed or angle outside the checked mesh envelope (Rulings 342, 351, 358, 362; FR-136), and a runs folder OpenFOAM cannot name,
/// can expand (<c>$</c>, <c>~</c>; FR-126), or that no longer exists on disk (FR-128).
/// </summary>
public static class RunSetupRefusals
{
    /// <summary>The codes of the setup refusals where a surface reports a code.</summary>
    public const string SpeedCode = "CFD-SETUP-SPEED",
        RunsFolderCode = "CFD-SETUP-RUNS-FOLDER",
        RunsFolderExpansionCode = "CFD-SETUP-RUNS-FOLDER-EXPANSION",
        RunsFolderMissingCode = "CFD-SETUP-RUNS-FOLDER-MISSING";

    /// <summary>Whether <paramref name="code"/> is any runs-folder refusal code (place/character, shell-expansion character, or missing chosen folder).</summary>
    public static bool IsRunsFolderCode(string? code) =>
        code is RunsFolderCode or RunsFolderExpansionCode or RunsFolderMissingCode;

    /// <summary>
    /// The checked 3D wing envelope active on every live product surface. Pinned to <see cref="CheckedWingEnvelope.InterimR351"/>
    /// until Wave-2 measured runs finish and an explicit owner ruling unlocks <see cref="CheckedWingEnvelope.WarmWaterBase"/> (Rulings 342, 358, 362).
    /// </summary>
    public static CheckedWingEnvelope ActiveEnvelope { get; } = CheckedWingEnvelope.InterimR351;

    /// <summary>The share above the passed point that still counts as passed: the 1.001 the checked-on note has always used.</summary>
    public const double Margin = 1.001;

    /// <summary>
    /// The highest speed over kinematic viscosity, per metre, that a wing run has passed its wall check at: Ruling 342 item 1, "the highest
    /// speed over viscosity that has passed, not the fitted 1.366e7 per metre: 30 kn in salt water at 15 °C, which passed at y+ p95 0.954
    /// and 0.934 on two wings", computed as "<c>MaxKnots</c> over the 15 °C salt viscosity, times 1.001". Derived from the water table
    /// (<c>IttcWater.csv</c>), never stored as a second number: 1.29909e7 per metre (Ruling 342 item 6). Angle is not in it (Ruling 343 item 3); the angle term is <see cref="SpeedOverViscosityLimitAt"/> (Ruling 351, FR-136).
    /// </summary>
    // assume: the limit is provisional (Ruling 342 item 5). Confirmed when FR-082's thinner cell or a new passing run gives evidence; if it
    // moves, only this definition moves, and the checked-on note and every refusal follow it.
    public static double SpeedOverViscosityLimit =>
        StudioSolvePlan.MaxKnots * DisciplinePresets.KnotsToMps / WaterTable.At(StudioSolvePlan.CheckedCelsius, OperatingPoints.SaltSalinityGPerKg).Nu * Margin;

    /// <summary>The highest angle size the full limit holds at: up to and including 3°, <see cref="SpeedOverViscosityLimit"/> applies (Ruling 351, FR-136).</summary>
    public const double FullLimitAlphaDeg = 3.0;

    /// <summary>
    /// What the limit is divided by for <c>|alphaDeg|</c> above <see cref="FullLimitAlphaDeg"/> and up to <see cref="StudioSolvePlan.MaxMeasuredThinCellAlphaDeg"/>
    /// (Ruling 351, FR-136): "refused beyond 1.29909e7 / 1.06, which is 1.22556e7 per metre".
    /// </summary>
    // assume: 1.06 is provisional, from run ee4eb867 (receipt 99f4a611: 30 kn, 6°, salt at 15 °C, y+ p95 1.0031 against 1, angle factor 1.0516 on
    // p95 and 1.0253 on max). Angles between 3° and 6° are assumed to lie between the two measured ends. It moves only on a new measured run,
    // which confirms it by passing or failing near the new limit at an angle above 3°. If it is too high a run is refused that would pass; if
    // too low a run spends about 2 h and fails its wall check.
    public const double AngleLimitFactor = 1.06;

    /// <summary>
    /// The highest speed over kinematic viscosity, per metre, that runs at <paramref name="alphaDeg"/> under <paramref name="envelope"/>
    /// (defaults to <see cref="ActiveEnvelope"/>). Symmetric in <c>|alphaDeg|</c> (FR-136): under <see cref="CheckedWingEnvelope.InterimR351"/>,
    /// <c>|alphaDeg| &lt;= 3°</c> gets the full <see cref="SpeedOverViscosityLimit"/>; <c>3° &lt; |alphaDeg| &lt;= 6°</c> gets that limit
    /// divided by <see cref="AngleLimitFactor"/>; above <c>6°</c> the full limit applies again (still noted in <see cref="StudioSolvePlan.CheckedOn"/>).
    /// </summary>
    public static double SpeedOverViscosityLimitAt(double alphaDeg, CheckedWingEnvelope? envelope = null) =>
        (envelope ?? ActiveEnvelope).SpeedOverViscosityLimitAt(alphaDeg);

    /// <summary>Whether <paramref name="speedMps"/> in <paramref name="water"/> at <paramref name="alphaDeg"/> is outside <paramref name="envelope"/> (defaults to <see cref="ActiveEnvelope"/>).</summary>
    public static bool OverLimit(double speedMps, WaterRecord water, double alphaDeg, CheckedWingEnvelope? envelope = null)
    {
        ArgumentNullException.ThrowIfNull(water);
        var env = envelope ?? ActiveEnvelope;
        return env.AngleOutsideBounds(alphaDeg) || speedMps / water.Nu > env.SpeedOverViscosityLimitAt(alphaDeg);
    }

    /// <summary>The fastest speed, in metres per second, that runs in <paramref name="water"/> at <paramref name="alphaDeg"/> under <paramref name="envelope"/> (defaults to <see cref="ActiveEnvelope"/>).</summary>
    public static double FastestMps(WaterRecord water, double alphaDeg, CheckedWingEnvelope? envelope = null)
    {
        ArgumentNullException.ThrowIfNull(water);
        return (envelope ?? ActiveEnvelope).SpeedOverViscosityLimitAt(alphaDeg) * water.Nu;
    }

    /// <summary>
    /// Checks a 3D wing point against <paramref name="envelope"/> (defaults to <see cref="ActiveEnvelope"/>) and returns a named
    /// <see cref="SetupRefusal"/> (<see cref="SpeedCode"/> + plain-words message), or null when the point is within the envelope.
    /// </summary>
    public static SetupRefusal? CheckAgainstEnvelope(
        double speedMps, WaterRecord water, SpeedUnit unit, double alphaDeg, CheckedWingEnvelope? envelope = null)
    {
        string? message = SpeedRefusal(speedMps, water, unit, alphaDeg, envelope);
        return message is null ? null : new SetupRefusal(SpeedCode, message);
    }

    /// <summary>
    /// Why a 3D wing run at <paramref name="speedMps"/> and <paramref name="alphaDeg"/> in <paramref name="water"/> is refused under
    /// <paramref name="envelope"/> (defaults to <see cref="ActiveEnvelope"/>), or null when within the envelope (Rulings 342, 351, 358, 362; FR-136).
    /// The experiment flag does not unlock it. The speeds are in <paramref name="unit"/>; the fastest is rounded down to two decimals, so
    /// the speed the message gives runs. Under <see cref="CheckedWingEnvelope.InterimR351"/>, for <c>3° &lt; |alphaDeg| &lt;= 6°</c>, the message
    /// gives both ways out: the fastest speed at this angle and, where true, that angles within 3° run at the asked speed.
    /// </summary>
    public static string? SpeedRefusal(double speedMps, WaterRecord water, SpeedUnit unit, double alphaDeg, CheckedWingEnvelope? envelope = null)
    {
        ArgumentNullException.ThrowIfNull(unit);
        ArgumentNullException.ThrowIfNull(water);
        var env = envelope ?? ActiveEnvelope;
        if (!OverLimit(speedMps, water, alphaDeg, env)) return null;

        if (env.EnforcesAngleBounds)
        {
            if (env.AngleOutsideBounds(alphaDeg))
                return string.Create(CultureInfo.InvariantCulture,
                    $"Angle {alphaDeg:0.##}° is outside the checked 3D wing range ({env.MinAlphaDeg:0.#}° to {env.MaxAlphaDeg:0.#}°). Choose an angle from {env.MinAlphaDeg:0.#}° to {env.MaxAlphaDeg:0.#}°."); // COPY-1555
            double envFastest = Math.Floor(FastestMps(water, alphaDeg, env) * unit.PerMetrePerSecond * 100) / 100;
            string envWater = WaterText(water);
            string envAsked = string.Create(CultureInfo.InvariantCulture, $"{speedMps * unit.PerMetrePerSecond:0.##} {unit.Name}");
            return string.Create(CultureInfo.InvariantCulture,
                $"The water is too warm for the checked mesh at {envAsked}: in {envWater} the fastest speed in the checked envelope is {envFastest:0.00} {unit.Name}. Choose that speed or slower."); // COPY-1554
        }

        double fastest = Math.Floor(FastestMps(water, alphaDeg, env) * unit.PerMetrePerSecond * 100) / 100;
        string inWater = WaterText(water);
        string asked = string.Create(CultureInfo.InvariantCulture, $"{speedMps * unit.PerMetrePerSecond:0.##} {unit.Name}");
        double angleSize = Math.Abs(alphaDeg);
        if (angleSize <= env.FullLimitAlphaDeg || angleSize > env.MaxAngleTermAlphaDeg || env.AngleLimitFactor <= 1.0)
            return string.Create(CultureInfo.InvariantCulture,
                $"The water is too warm for the mesh at {asked}: in {inWater} the fastest speed that runs is {fastest:0.00} {unit.Name}. Choose that speed or slower."); // COPY-1200
        string message = string.Create(CultureInfo.InvariantCulture,
            $"The water is too warm for the mesh at {asked} and {alphaDeg:0.##}°: in {inWater} the fastest speed that runs at {alphaDeg:0.##}° is {fastest:0.00} {unit.Name}. Choose that speed or slower."); // COPY-1370
        if (OverLimit(speedMps, water, env.FullLimitAlphaDeg, env)) return message;
        return alphaDeg < 0
            ? message + $" Between -3° and 3°, {asked} runs." // COPY-1556
            : message + $" At 3° or less, {asked} runs."; // COPY-1371
    }

    /// <summary><c>cfd-run run</c>'s one override of the speed refusal (Ruling 345 item 2): console only, never Studio or the Run area.</summary>
    public const string BeyondLimitFlag = "--beyond-checked-limit";

    /// <summary>The code on the first entry of a run started past the limit with <see cref="BeyondLimitFlag"/>.</summary>
    public const string BeyondLimitCode = "CFD-SETUP-BEYOND-LIMIT";

    /// <summary>The label of a run started past the limit: in its record's first event and beside its result.</summary>
    public const string BeyondLimitLabel =
        "Run beyond the checked limit: no run this fast for the mesh in this water has passed its wall check. Read the result as a test of the limit, not as a checked result."; // COPY-1204

    /// <summary>What a run started past the limit records in its first event; null when the point is within <paramref name="envelope"/> (defaults to <see cref="ActiveEnvelope"/>).</summary>
    public static CfdRun.CfdRunStartNote? BeyondLimitNote(double speedMps, WaterRecord water, double alphaDeg, CheckedWingEnvelope? envelope = null) =>
        OverLimit(speedMps, water, alphaDeg, envelope) ? new(BeyondLimitCode, BeyondLimitLabel) : null;

    /// <summary>The water as the refusal names it: salt or fresh, at its temperature.</summary>
    private static string WaterText(WaterRecord water)
    {
        string kind = water.SalinityGPerKg >= OperatingPoints.SaltSalinityGPerKg - 1e-9 ? "salt water"
            : water.SalinityGPerKg <= 0 ? "fresh water"
            : string.Create(CultureInfo.InvariantCulture, $"water of {water.SalinityGPerKg:0.#} g/kg salt");
        return string.Create(CultureInfo.InvariantCulture, $"{kind} at {water.TemperatureC:0.#} °C");
    }

    /// <summary>
    /// Whether a character outside ASCII is refused in a runs folder. OpenFOAM's rule (below) is byte-wise and admits every byte of an
    /// accented letter; Ruling 344 item 3 has one live start under a folder with an accented letter decide it.
    /// </summary>
    // Verified 2026-12-16 by the live start in docs/proof/setup-refusals: the 2D section case meshed, checked and iterated under "Zoë".
    // assume: the 3D wing's mesher, decomposePar and mpirun take such a folder too (not run); confirmed by a 3D run under one; if one
    // fails, this becomes true and such folders are refused by name like the quotes.
    public const bool RefusesNonAscii = false;

    /// <summary>
    /// The first character of <paramref name="folder"/> OpenFOAM cannot safely hold in a case path, or null when it can hold them all.
    /// Includes OpenFOAM v2512's <c>Foam::fileName::valid(char c)</c> rule (quotes and C-locale white space other than space, since
    /// <c>allowSpaceInFileName 1</c> is set in <c>controlDict</c>) plus <c>$</c> and <c>~</c> (FR-126: OpenFOAM can expand them in case paths).
    /// </summary>
    public static char? RefusedCharacter(string folder)
    {
        ArgumentNullException.ThrowIfNull(folder);
        foreach (char c in folder)
            if (c is '"' or '\'' or '\t' or '\n' or '\v' or '\f' or '\r' or '$' or '~' || (RefusesNonAscii && c > '\u007f'))
                return c;
        return null;
    }

    /// <summary>The first shell/OpenFOAM expansion character (<c>$</c> or <c>~</c>, FR-126) in <paramref name="folder"/>, or null.</summary>
    public static char? ExpansionCharacter(string folder)
    {
        ArgumentNullException.ThrowIfNull(folder);
        foreach (char c in folder)
            if (c is '$' or '~')
                return c;
        return null;
    }

    /// <summary>
    /// Checks <paramref name="folder"/> against the local-drive place rule, OpenFOAM file-name characters (Ruling 344), and expansion
    /// characters (<c>$</c>, <c>~</c>; FR-126). Returns the named refusal (<see cref="RunsFolderCode"/> or
    /// <see cref="RunsFolderExpansionCode"/>) and plain-words message for <paramref name="choice"/>, or null when allowed.
    /// </summary>
    public static SetupRefusal? CheckRunsFolder(string folder, RunsFolderChoice choice)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(folder);
        string full = Path.GetFullPath(folder);
        if (!IsOnALocalDrive(folder, full))
        {
            string place = $"The solver cannot keep runs in {full}: runs are kept on a drive of this computer, in a folder whose path starts with a drive letter, such as C:\\CFD runs, and has no \"..\" in it."; // COPY-1309
            string message = choice switch
            {
                RunsFolderChoice.CfdRunCommand => place + " Name another folder with --runs.",
                RunsFolderChoice.Chosen => place + " Choose another folder.",
                _ => place + " Choose another folder: in the app with Change runs folder, in the Run area or in Studio's simulation setup, or on the command line with cfd-workbench cfd-run run --runs <folder>.",
            };
            return new(RunsFolderCode, message);
        }
        if (RefusedCharacter(full) is not { } c) return null;
        string named = CharacterName(c);
        if (c is '$' or '~')
        {
            string expansion = choice switch
            {
                RunsFolderChoice.CfdRunCommand =>
                    $"The solver cannot keep runs in {full}: OpenFOAM can expand {named} in a case path. Name another folder with --runs.", // COPY-1550
                RunsFolderChoice.Chosen =>
                    $"The solver cannot keep runs in {full}: OpenFOAM can expand {named} in a case path. Choose a folder whose path has no dollar sign or tilde.", // COPY-1551
                _ =>
                    $"The solver cannot keep runs in {full}: OpenFOAM can expand {named} in a case path. Choose a folder whose path has no dollar sign or tilde: in the app with Change runs folder, in the Run area or in Studio's simulation setup, or on the command line with cfd-workbench cfd-run run --runs <folder>.", // COPY-1552
            };
            return new(RunsFolderExpansionCode, expansion);
        }
        string charMessage = choice switch
        {
            RunsFolderChoice.CfdRunCommand =>
                $"The solver cannot keep runs in {full}: OpenFOAM cannot read a path with {named} in it. Name another folder with --runs.", // COPY-1201
            RunsFolderChoice.Chosen =>
                $"The solver cannot keep runs in {full}: OpenFOAM cannot read a path with {named} in it. Choose a folder whose path has no such character.", // COPY-1295
            _ =>
                $"The solver cannot keep runs in {full}: OpenFOAM cannot read a path with {named} in it. Choose a folder whose path has no such character: in the app with Change runs folder, in the Run area or in Studio's simulation setup, or on the command line with cfd-workbench cfd-run run --runs <folder>.", // COPY-1202
        };
        return new(RunsFolderCode, charMessage);
    }

    /// <summary>
    /// Why runs cannot be kept in <paramref name="folder"/>, by the character and the folder, with how to choose another folder where the
    /// person is (<paramref name="choice"/>); null when OpenFOAM can name it (Ruling 344 items 2 and 4; FR-126). A folder off this computer's own
    /// drives is refused first (<see cref="IsOnALocalDrive"/>, COPY-1309).
    /// </summary>
    public static string? RunsFolderRefusal(string folder, RunsFolderChoice choice) =>
        CheckRunsFolder(folder, choice)?.Message;

    /// <summary>
    /// Checks at run start that a user-chosen runs folder still exists on disk (FR-128). Returns <see cref="RunsFolderMissingCode"/> and a
    /// plain-words message naming the folder if it was removed, or null when it exists.
    /// </summary>
    public static SetupRefusal? MissingChosenRunsFolderRefusal(string folder)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(folder);
        string full = Path.GetFullPath(folder);
        if (Directory.Exists(full)) return null;
        return new(RunsFolderMissingCode,
            $"The chosen runs folder {full} is no longer on this computer. Restore the folder, choose another runs folder with Change runs folder, or switch back to the default folder."); // COPY-1553
    }

    /// <summary>
    /// The place rule (Security lens C1 on FR-117): the WSL path rule <c>SolverLauncherPolicy.ToWslPath</c> applies at staging, after
    /// retention has run and the run folder is made, so it is checked here first. The full path starts with a drive letter, a colon and a
    /// separator (no UNC <c>\\server\share</c>, no device path <c>\\?\</c> or <c>\\.\</c>, no <c>\\wsl$\</c>); a fully qualified path as
    /// given has no <c>..</c> segment (a relative one is resolved first, as <c>--runs</c> takes it); and the drive is not a network drive.
    /// </summary>
    public static bool IsOnALocalDrive(string folder, string full)
    {
        if (full.Length < 3 || !char.IsAsciiLetter(full[0]) || full[1] != ':' || full[2] is not ('\\' or '/')) return false;
        if (Path.IsPathFullyQualified(folder) && folder.Split('\\', '/').Any(segment => segment == "..")) return false;
        return DriveTypeOf(full[..3]) != DriveType.Network;
    }

    /// <summary>The drive's type; a drive that cannot be read is Unknown, so a removed drive is not refused here (staging names it).</summary>
    internal static Func<string, DriveType> DriveTypeOf { get; set; } = root =>
    {
        try { return new DriveInfo(root).DriveType; }
        catch (Exception e) when (e is ArgumentException or IOException or UnauthorizedAccessException) { return DriveType.Unknown; }
    };

    private static string CharacterName(char c) => c switch
    {
        '\'' => "an apostrophe (')",
        '"' => "a quotation mark (\")",
        '$' => "a dollar sign ($)",
        '~' => "a tilde (~)",
        '\t' => "a tab",
        '\n' or '\r' or '\v' or '\f' => "a line break",
        _ => $"the letter {c}"
    };
}
