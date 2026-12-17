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

/// <summary>
/// The two refusals a run gets at setup, before anything is staged, from this one place for every surface that starts a run
/// (Studio <c>/solve</c> in the window and on the command line, the Run area, <c>cfd-run run</c>):
/// a speed the mesh cannot resolve in the stated water (Ruling 342), and a runs folder OpenFOAM cannot name (Ruling 344).
/// </summary>
public static class RunSetupRefusals
{
    /// <summary>The codes of the two refusals where a surface reports a code (<c>cfd-run run</c>, the runs-folder refusal everywhere).</summary>
    public const string SpeedCode = "CFD-SETUP-SPEED", RunsFolderCode = "CFD-SETUP-RUNS-FOLDER";

    /// <summary>The share above the passed point that still counts as passed: the 1.001 the checked-on note has always used.</summary>
    public const double Margin = 1.001;

    /// <summary>
    /// The highest speed over kinematic viscosity, per metre, that a wing run has passed its wall check at: Ruling 342 item 1, "the highest
    /// speed over viscosity that has passed, not the fitted 1.366e7 per metre: 30 kn in salt water at 15 °C, which passed at y+ p95 0.954
    /// and 0.934 on two wings", computed as "<c>MaxKnots</c> over the 15 °C salt viscosity, times 1.001". Derived from the water table
    /// (<c>IttcWater.csv</c>), never stored as a second number: 1.29909e7 per metre (Ruling 342 item 6). Angle is not in it (Ruling 343 item 3); the angle term is <see cref="SpeedOverViscosityLimitAt"/> (Ruling 351).
    /// </summary>
    // assume: the limit is provisional (Ruling 342 item 5). Confirmed when FR-082's thinner cell or a new passing run gives evidence; if it
    // moves, only this definition moves, and the checked-on note and every refusal follow it.
    public static double SpeedOverViscosityLimit =>
        StudioSolvePlan.MaxKnots * DisciplinePresets.KnotsToMps / WaterTable.At(StudioSolvePlan.CheckedCelsius, OperatingPoints.SaltSalinityGPerKg).Nu * Margin;

    /// <summary>The highest angle the full limit holds at: up to and including it, <see cref="SpeedOverViscosityLimit"/> applies (Ruling 351).</summary>
    public const double FullLimitAlphaDeg = 3.0;

    /// <summary>
    /// What the limit is divided by above <see cref="FullLimitAlphaDeg"/> and up to <see cref="StudioSolvePlan.MaxMeasuredThinCellAlphaDeg"/>
    /// (Ruling 351): "refused beyond 1.29909e7 / 1.06, which is 1.22556e7 per metre".
    /// </summary>
    // assume: 1.06 is provisional, from run ee4eb867 (receipt 99f4a611: 30 kn, 6°, salt at 15 °C, y+ p95 1.0031 against 1, angle factor 1.0516 on
    // p95 and 1.0253 on max). Angles between 3° and 6° are assumed to lie between the two measured ends. It moves only on a new measured run,
    // which confirms it by passing or failing near the new limit at an angle above 3°. If it is too high a run is refused that would pass; if
    // too low a run spends about 2 h and fails its wall check.
    public const double AngleLimitFactor = 1.06;

    /// <summary>
    /// The highest speed over kinematic viscosity, per metre, that runs at <paramref name="alphaDeg"/> (Ruling 351): up to and including 3°
    /// the full <see cref="SpeedOverViscosityLimit"/>; above 3° and up to 6° that limit divided by <see cref="AngleLimitFactor"/>; above 6°
    /// the full limit again, because this rule does not refuse there ("Above 6°: not refused, still noted, and measured next").
    /// </summary>
    public static double SpeedOverViscosityLimitAt(double alphaDeg) =>
        alphaDeg > FullLimitAlphaDeg && alphaDeg <= StudioSolvePlan.MaxMeasuredThinCellAlphaDeg
            ? SpeedOverViscosityLimit / AngleLimitFactor
            : SpeedOverViscosityLimit;

    /// <summary>Whether <paramref name="speedMps"/> in <paramref name="water"/> at <paramref name="alphaDeg"/> is over <see cref="SpeedOverViscosityLimitAt"/>.</summary>
    public static bool OverLimit(double speedMps, WaterRecord water, double alphaDeg)
    {
        ArgumentNullException.ThrowIfNull(water);
        return speedMps / water.Nu > SpeedOverViscosityLimitAt(alphaDeg);
    }

    /// <summary>The fastest speed, in metres per second, that runs in <paramref name="water"/> at <paramref name="alphaDeg"/>.</summary>
    public static double FastestMps(WaterRecord water, double alphaDeg)
    {
        ArgumentNullException.ThrowIfNull(water);
        return SpeedOverViscosityLimitAt(alphaDeg) * water.Nu;
    }

    /// <summary>
    /// Why a 3D wing run at <paramref name="speedMps"/> and <paramref name="alphaDeg"/> in <paramref name="water"/> is refused, or null when it
    /// is not over the limit (Ruling 342 item 2, Ruling 351). The experiment flag does not unlock it. The speeds are in
    /// <paramref name="unit"/>; the fastest is rounded down to two decimals, so the speed the message gives runs. Above 3° the message gives
    /// both ways out: the fastest speed at this angle and, where true, that 3° or less runs at the asked speed.
    /// </summary>
    public static string? SpeedRefusal(double speedMps, WaterRecord water, SpeedUnit unit, double alphaDeg)
    {
        ArgumentNullException.ThrowIfNull(unit);
        if (!OverLimit(speedMps, water, alphaDeg)) return null;
        double fastest = Math.Floor(FastestMps(water, alphaDeg) * unit.PerMetrePerSecond * 100) / 100;
        string inWater = WaterText(water);
        string asked = string.Create(CultureInfo.InvariantCulture, $"{speedMps * unit.PerMetrePerSecond:0.##} {unit.Name}");
        if (alphaDeg is <= FullLimitAlphaDeg or > StudioSolvePlan.MaxMeasuredThinCellAlphaDeg)
            return string.Create(CultureInfo.InvariantCulture,
                $"The water is too warm for the mesh at {asked}: in {inWater} the fastest speed that runs is {fastest:0.00} {unit.Name}. Choose that speed or slower."); // COPY-1200
        string message = string.Create(CultureInfo.InvariantCulture,
            $"The water is too warm for the mesh at {asked} and {alphaDeg:0.##}°: in {inWater} the fastest speed that runs at {alphaDeg:0.##}° is {fastest:0.00} {unit.Name}. Choose that speed or slower."); // COPY-1370
        return OverLimit(speedMps, water, FullLimitAlphaDeg)
            ? message
            : message + $" At 3° or less, {asked} runs."; // COPY-1371
    }

    /// <summary><c>cfd-run run</c>'s one override of the speed refusal (Ruling 345 item 2): console only, never Studio or the Run area.</summary>
    public const string BeyondLimitFlag = "--beyond-checked-limit";

    /// <summary>The code on the first entry of a run started past the limit with <see cref="BeyondLimitFlag"/>.</summary>
    public const string BeyondLimitCode = "CFD-SETUP-BEYOND-LIMIT";

    /// <summary>The label of a run started past the limit: in its record's first event and beside its result.</summary>
    public const string BeyondLimitLabel =
        "Run beyond the checked limit: no run this fast for the mesh in this water has passed its wall check. Read the result as a test of the limit, not as a checked result."; // COPY-1204

    /// <summary>What a run started past the limit records in its first event; null when <paramref name="speedMps"/> is within it.</summary>
    public static CfdRun.CfdRunStartNote? BeyondLimitNote(double speedMps, WaterRecord water, double alphaDeg) =>
        OverLimit(speedMps, water, alphaDeg) ? new(BeyondLimitCode, BeyondLimitLabel) : null;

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
    /// The first character of <paramref name="folder"/> OpenFOAM cannot hold in a file name, or null when it can hold them all. The set is
    /// OpenFOAM v2512's own rule, <c>Foam::fileName::valid(char c)</c> in
    /// <c>src/OpenFOAM/primitives/strings/fileName/fileNameI.H</c> lines 102-110 (read from the qualified distro's
    /// <c>/usr/lib/openfoam/openfoam2512</c>): <c>c != '"' &amp;&amp; c != '\'' &amp;&amp; (!isspace(c) || (allowSpaceInFileName &amp;&amp; c == ' '))</c>.
    /// The run's own controlDict sets <c>allowSpaceInFileName 1</c> (<c>SolverLauncherPolicy.EmitUserControlDict</c>; its default, 0 off
    /// Windows, is <c>fileName.C</c> lines 43-49), so a space is admitted; a quote never is, nor any other C-locale white space
    /// (tab, line feed, vertical tab, form feed, carriage return).
    /// </summary>
    public static char? RefusedCharacter(string folder)
    {
        ArgumentNullException.ThrowIfNull(folder);
        foreach (char c in folder)
            if (c is '"' or '\'' or '\t' or '\n' or '\v' or '\f' or '\r' || (RefusesNonAscii && c > '\u007f'))
                return c;
        return null;
    }

    /// <summary>
    /// Why runs cannot be kept in <paramref name="folder"/>, by the character and the folder, with how to choose another folder where the
    /// person is (<paramref name="choice"/>); null when OpenFOAM can name it (Ruling 344 items 2 and 4). A folder off this computer's own
    /// drives is refused first (<see cref="IsOnALocalDrive"/>, COPY-1309).
    /// </summary>
    public static string? RunsFolderRefusal(string folder, RunsFolderChoice choice)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(folder);
        string full = Path.GetFullPath(folder);
        if (!IsOnALocalDrive(folder, full))
        {
            string place = $"The solver cannot keep runs in {full}: runs are kept on a drive of this computer, in a folder whose path starts with a drive letter, such as C:\\CFD runs, and has no \"..\" in it."; // COPY-1309
            return choice switch
            {
                RunsFolderChoice.CfdRunCommand => place + " Name another folder with --runs.",
                RunsFolderChoice.Chosen => place + " Choose another folder.",
                _ => place + " Choose another folder: in the app with Change runs folder, in the Run area or in Studio's simulation setup, or on the command line with cfd-workbench cfd-run run --runs <folder>.",
            };
        }
        if (RefusedCharacter(full) is not { } c) return null;
        string named = CharacterName(c);
        return choice switch
        {
            RunsFolderChoice.CfdRunCommand =>
                $"The solver cannot keep runs in {full}: OpenFOAM cannot read a path with {named} in it. Name another folder with --runs.", // COPY-1201
            RunsFolderChoice.Chosen =>
                $"The solver cannot keep runs in {full}: OpenFOAM cannot read a path with {named} in it. Choose a folder whose path has no such character.", // COPY-1295
            _ =>
                $"The solver cannot keep runs in {full}: OpenFOAM cannot read a path with {named} in it. Choose a folder whose path has no such character: in the app with Change runs folder, in the Run area or in Studio's simulation setup, or on the command line with cfd-workbench cfd-run run --runs <folder>.", // COPY-1202
        };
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
        '\t' => "a tab",
        '\n' or '\r' or '\v' or '\f' => "a line break",
        _ => $"the letter {c}"
    };
}
