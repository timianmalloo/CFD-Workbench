using System.Globalization;

namespace CfdWorkbench.Analysis.SolverSetup;

/// <summary>
/// The outcome lines the setup executor writes (Ruling 340). The window and the console show the same line for the same step, so
/// they live below both (DESIGN.md COPY-1220 to COPY-1235). No line asks the user to type a command (SETUP-04).
/// </summary>
public static class SetupRunCopy
{
    public const string AlreadyDone = "Already done; setup checked it on this computer.";                                          // COPY-1220
    public const string WslTurnedOn = "Windows turned on WSL. It needs a restart to finish.";                                         // COPY-1221
    public const string RestartNeeded =
        "Restart Windows, then open CFD Workbench and continue setup. Setup continues where it stopped; it never restarts Windows itself."; // COPY-1222
    public const string HandInstalledFormat = "The solver set up by hand ({0}) is used as it is. Setup does not change it.";      // COPY-1223
    public const string NameTakenFormat =
        "A Linux named {0} is already on this computer, and setup did not make it. Setup leaves it as it is and stops here.";     // COPY-1224
    public const string DiskLowFormat = "Setup needs {0} GB free on this drive and finds {1} GB. Nothing was downloaded.";        // COPY-1225
    public const string DiskUnknown = "Setup could not read the free space on this drive, so it did not start the download.";     // COPY-1226
    public const string KeyMismatch = "The package source's signing key did not match the tested key, so setup did not use it.";  // COPY-1227
    public const string StoppedByYou = "Stopped by you.";                                                                           // COPY-1228
    public const string RemovedByRunFormat = "Removed {0}, which this run made.";                                                  // COPY-1229
    public const string DoneInFormat = "Done in {0} s.";                                                                            // COPY-1230
    public const string DownloadedFormat = "{0} MB downloaded.";                                                                    // COPY-1231
    public const string BusyElsewhere = "Setup is already running in another window.";                                             // COPY-1232
    public const string NothingToRemove = "Setup made nothing here to remove.";                                                    // COPY-1233
    public const string RemovedFormat = "Removed {0}.";                                                                             // COPY-1234
    public const string NotMadeBySetupFormat = "Setup did not make {0}, so it leaves it as it is.";                                // COPY-1235

    public static string HandInstalled(string distro) => string.Format(CultureInfo.InvariantCulture, HandInstalledFormat, distro);
    public static string NameTaken(string distro) => string.Format(CultureInfo.InvariantCulture, NameTakenFormat, distro);
    public static string RemovedByRun(string what) => string.Format(CultureInfo.InvariantCulture, RemovedByRunFormat, what);
    public static string Removed(string what) => string.Format(CultureInfo.InvariantCulture, RemovedFormat, what);
    public static string NotMadeBySetup(string what) => string.Format(CultureInfo.InvariantCulture, NotMadeBySetupFormat, what);

    public static string DiskLow(long neededBytes, long freeBytes) => string.Format(CultureInfo.InvariantCulture, DiskLowFormat,
        Math.Ceiling(neededBytes / 1e9).ToString("0", CultureInfo.InvariantCulture),
        Math.Floor(freeBytes / 1e9).ToString("0", CultureInfo.InvariantCulture));

    /// <summary>"Done in 6.5 s." and, when the step downloaded something, "388 MB downloaded.".</summary>
    public static string DoneIn(long durationMs, long bytes)
    {
        string line = string.Format(CultureInfo.InvariantCulture, DoneInFormat, (durationMs / 1000.0).ToString("0.0", CultureInfo.InvariantCulture));
        return bytes > 0
            ? line + " " + string.Format(CultureInfo.InvariantCulture, DownloadedFormat, Math.Round(bytes / 1e6, MidpointRounding.AwayFromZero).ToString("0", CultureInfo.InvariantCulture))
            : line;
    }

    /// <summary>Every line, for the SETUP-04 no-command lint.</summary>
    public static IReadOnlyList<string> All() =>
    [
        AlreadyDone, WslTurnedOn, RestartNeeded, HandInstalledFormat, NameTakenFormat, DiskLowFormat, DiskUnknown, KeyMismatch,
        StoppedByYou, RemovedByRunFormat, DoneInFormat, DownloadedFormat, BusyElsewhere, NothingToRemove, RemovedFormat, NotMadeBySetupFormat
    ];
}
