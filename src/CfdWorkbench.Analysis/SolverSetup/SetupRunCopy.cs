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

    // SETUP r1: a wait a person can see says what is awaited and for how long, and ends only by its result or by Stop.
    public const string WaitingFormat = "Waiting for {0}: {1} seconds so far. It goes on by itself; Stop ends it.";                 // COPY-2760
    public const string NoDataFormat = "No data for {0} seconds. {1} of {2} MB are here. The download goes on by itself when data comes."; // COPY-2761
    public const string WslPartMissing = "On, but Windows' virtual machine part is missing. The step that turns on WSL adds it.";     // COPY-2762
    public const string ForWsl = "WSL to answer";                                                                                   // COPY-2763
    public const string ForWindows = "Windows to turn on WSL";                                                                      // COPY-2763
    public const string ForImport = "Windows to create the private Linux";                                                          // COPY-2763
    public const string ForLinux = "the private Linux to answer";                                                                   // COPY-2763
    public const string ForLock = "the private Linux to finish its own updates";                                                    // COPY-2763
    public const string ForIndex = "OpenFOAM's package list";                                                                       // COPY-2763
    public const string ForPackages = "OpenFOAM's packages to be fetched and installed";                                            // COPY-2763
    public const string ForRepair = "an earlier install to be repaired";                                                            // COPY-2763
    public const string ForKey = "the package source's signing key";                                                                // COPY-2763
    public const string ForStart = "OpenFOAM to start";                                                                             // COPY-2763
    public const string ForTest = "the test run to finish";                                                                         // COPY-2763
    public const string ForRemoval = "Windows to remove the private Linux";                                                         // COPY-2763

    public const string NotProvenFormat =
        "Setup cannot prove that it made {0}, so it leaves it as it is. If you do not need it, Technical details shows how to remove it yourself."; // COPY-2766
    public const string HeldFormat = "Waiting for {0}: {1} seconds so far. This cannot be stopped half-way.";                     // COPY-2767
    public const string TestAgain = "The solver has to be tested again: its last test was not in the Linux that is there now, or does not say which it ran in. Run: cfd-workbench solver-setup survey"; // COPY-2775
    public const string CannotTell = "Cannot tell whether the Linux the solver was tested in is still there: Windows' list of Linuxes cannot be read. Try again."; // COPY-2776
    public const string StoreReadOnly = "This store can only be read, so the solver cannot be tested again in it. To test on this computer, run without --store: cfd-workbench solver-setup survey"; // COPY-2777
    public const string Gone = "The Linux the solver was tested in is no longer there. To install it again run: cfd-workbench solver-setup run"; // COPY-2778
    public const string StoreReadOnlyGone = "This store can only be read, and the Linux the solver was tested in is no longer there. To install on this computer, run without --store: cfd-workbench solver-setup run"; // COPY-2779
    public const string NotesDiskFullFormat = "Setup cannot write its notes: drive {0} is full. Setup needs {1} GB free there. Free some space, then try again."; // COPY-2768
    public const string NotesDeniedFormat = "Setup cannot write its notes in its folder on drive {0}. Check that the folder may be written to, then try again."; // COPY-2769

    public const string OlderLinuxFormat =
        "Setup cannot tell whether {0} is still the Linux that an earlier version of it made, so it changes nothing in it and does not remove it; if you do not need it, Technical details shows how to remove it yourself, and setup can then make a new one."; // COPY-2770
    public const string MarkUnreadableFormat =
        "Setup could not read its own mark in the Linux {0}, so it leaves it as it is. Try again; if this repeats, copy a report.";          // COPY-2771
    public const string RemoveNoticeFormat =
        "This removes the Linux {0} in {1}, with everything in it. Setup looks once more whether it is the one it made, then asks Windows to remove it by its name. Do not replace it in that moment: Windows would remove the new one."; // COPY-2772

    public static string OlderLinux(string distro) => string.Format(CultureInfo.InvariantCulture, OlderLinuxFormat, distro);
    public static string MarkUnreadable(string distro) => string.Format(CultureInfo.InvariantCulture, MarkUnreadableFormat, distro);
    public static string RemoveNotice(string distro, string folder) => string.Format(CultureInfo.InvariantCulture, RemoveNoticeFormat, distro, folder);
    public static string NotProven(string distro) => string.Format(CultureInfo.InvariantCulture, NotProvenFormat, distro);
    public static string Held(string what, int seconds) => string.Format(CultureInfo.InvariantCulture, HeldFormat, what, seconds);
    public static string NotesDiskFull(string drive, long neededBytes) => string.Format(CultureInfo.InvariantCulture, NotesDiskFullFormat, drive,
        Math.Ceiling(neededBytes / 1e9).ToString("0", CultureInfo.InvariantCulture));
    public static string NotesDenied(string drive) => string.Format(CultureInfo.InvariantCulture, NotesDeniedFormat, drive);
    public static string Waiting(string what, int seconds) => string.Format(CultureInfo.InvariantCulture, WaitingFormat, what, seconds);
    public static string NoData(int seconds, long bytes, long total) => string.Format(CultureInfo.InvariantCulture, NoDataFormat, seconds,
        Math.Round(bytes / 1e6), Math.Round(total / 1e6));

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
        StoppedByYou, RemovedByRunFormat, DoneInFormat, DownloadedFormat, BusyElsewhere, NothingToRemove, RemovedFormat, NotMadeBySetupFormat,
        NotProvenFormat, OlderLinuxFormat, MarkUnreadableFormat, RemoveNoticeFormat, HeldFormat, NotesDiskFullFormat, NotesDeniedFormat, WaitingFormat, NoDataFormat, WslPartMissing, ForWsl, ForWindows, ForImport, ForLinux, ForLock, ForIndex, ForPackages, ForRepair, ForKey,
        ForStart, ForTest, ForRemoval
    ];
}
