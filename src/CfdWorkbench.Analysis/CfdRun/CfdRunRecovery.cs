using System.Globalization;
using CfdWorkbench.Core;

namespace CfdWorkbench.Analysis.CfdRun;

/// <summary>One thing a survey of a runs root has to say: a run, or a log that cannot be judged (<paramref name="Run"/> is null).</summary>
/// <param name="Scan">The scan of the run's own distro for its run key; null when none was made.</param>
public sealed record CfdRunFinding(string CaseDirectory, CfdRunLogState State, CfdLoggedRun? Run, OrphanScanResult? Scan, string Text);

/// <summary>Looks in a distro for every process that holds a run key.</summary>
public delegate Task<OrphanScanResult> CfdDistroScan(string distro, string runKey, CancellationToken ct);

/// <summary>
/// The one reader of the run logs under a runs root (FR-197, Rulings 377 and 414): what was interrupted, what finished and is absent from
/// the open project, and the two acts of the person. It stops no process, and claims nothing about saving.
/// </summary>
public static class CfdRunRecovery
{
    public const string RefusedCode = "CFD-RUN-ACT-REFUSED";

    /// <summary>The scan of the product. A distro may be starting cold here, so it has the general limit of a distro call.</summary>
    public static CfdDistroScan DistroScan(string runsRoot) =>
        (distro, runKey, ct) => new LocalCfdRunSubstrate(runsRoot, activationPathOrDistro: distro).ScanOrphansAsync(runKey, ct);

    /// <summary>Every interrupted run under <paramref name="runsRoot"/>, scanned for in its own distro, and every log that cannot be judged. A run in flight is not one.</summary>
    public static async Task<IReadOnlyList<CfdRunFinding>> RecoverInterruptedRunsAsync(string runsRoot, CfdDistroScan scan, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(scan);
        var found = new List<CfdRunFinding>();
        foreach (var log in CfdRunLog.CaseFolders(runsRoot).Select(CfdRunLog.Read))
        {
            if (log.State is CfdRunLogState.Newer or CfdRunLogState.Damaged or CfdRunLogState.CannotTell)
                found.Add(new CfdRunFinding(log.CaseDirectory, log.State, null, null, UnusableText(log)));
            if (log.State != CfdRunLogState.Interrupted) continue;
            foreach (var run in log.Runs.Where(r => r.Interrupted))
            {
                var seen = await ScanAsync(scan, run, ct).ConfigureAwait(false);
                found.Add(new CfdRunFinding(log.CaseDirectory, log.State, run, seen, InterruptedText(log.CaseDirectory, run, seen)));
            }
        }
        return found;
    }

    /// <summary>
    /// The ended runs of designs that the open project holds, and whose run it does not (Ruling 414 D2). A closed run is not reported. It says
    /// nothing of another project: a copy of a project holds the same accepted ids.
    /// </summary>
    public static IReadOnlyList<CfdRunFinding> FindAbsent(string runsRoot, Func<string, bool> holdsAccepted, Func<string, bool> holdsRun)
    {
        ArgumentNullException.ThrowIfNull(holdsAccepted);
        ArgumentNullException.ThrowIfNull(holdsRun);
        return [.. CfdRunLog.CaseFolders(runsRoot).Select(CfdRunLog.Read)
            .Where(log => log.State is CfdRunLogState.Ended or CfdRunLogState.Closed or CfdRunLogState.Interrupted)
            .SelectMany(log => log.Runs.Where(r => r.EndState is not null && !r.Closed && holdsAccepted(r.AcceptedId) && !holdsRun(r.RunId))
                .Select(r => new CfdRunFinding(log.CaseDirectory, CfdRunLogState.Ended, r, null,
                    string.Format(CultureInfo.InvariantCulture, AbsentFormat, Design(r), Time(r), log.CaseDirectory))))];
    }

    /// <summary>Acknowledges one run after a clean scan: an interrupted one, or an ended one that is absent from a project. Returns why not, or null.</summary>
    public static async Task<string?> CloseAsync(string runsRoot, string runId, CfdDistroScan scan, TimeProvider? clock = null, CancellationToken ct = default)
    {
        if (CfdRunLog.CaseFolders(runsRoot).FirstOrDefault(c => CfdRunLog.Names(c, runId)) is not { } folder) return NoSuchRun;
        using var hold = CfdRunLogHold.TryTake(folder);
        if (hold is null) return InUse;
        var log = hold.Judge();
        if (log.State == CfdRunLogState.Newer) return NewerRefused;
        if (log is { State: CfdRunLogState.Damaged, Places: null }) return DamagedRefused;
        if (log.State == CfdRunLogState.Damaged || log.Torn) return CannotClose;
        var run = log.Runs.Single(r => r.RunId == runId);
        if (run.Closed) return AlreadyClosed;
        if (await RefusedByScanAsync(scan, [run], ct).ConfigureAwait(false) is { } refused) return refused;
        try { hold.Closed(runId, (clock ?? TimeProvider.System).GetUtcNow()); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return NotWritten; }
        return null;
    }

    /// <summary>
    /// Deletes a case folder with its results, by run id or folder name, after a clean scan of every distro its runs were started in. The log
    /// goes last, so a deletion that is cut off leaves a folder that still reads as it did. Returns why not, or null.
    /// </summary>
    public static async Task<string?> DeleteAsync(string runsRoot, string runIdOrFolder, CfdDistroScan scan, CancellationToken ct = default)
    {
        string root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(runsRoot));
        string[] matches = [.. CfdRunLog.CaseFolders(root).Where(c => CfdRunLog.Names(c, runIdOrFolder)
            || Path.GetRelativePath(root, c).Split(Path.DirectorySeparatorChar) is var parts && (parts[0] == runIdOrFolder && parts[0] != "runs" || parts[^1] == runIdOrFolder))];
        if (matches is not [var folder]) return matches.Length == 0 ? NoSuchRun : ManyFolders;
        using (var hold = CfdRunLogHold.TryTake(folder))
        {
            if (hold is null) return InUse;
            var log = hold.Judge();
            if (log.State == CfdRunLogState.Newer) return NewerRefused;
            if ((log.State == CfdRunLogState.Damaged ? log.Places : log.Runs) is not { } started) return DamagedRefused;
            if (log.State == CfdRunLogState.Ended && !log.Torn) return EndedRefused;
            if (Directory.EnumerateDirectories(folder).Any(CfdRunLog.AnyBelow)) return HoldsAnother;
            if (await RefusedByScanAsync(scan, started, ct).ConfigureAwait(false) is { } refused) return refused;
            try
            {
                foreach (string dir in Directory.GetDirectories(folder)) Directory.Delete(dir, recursive: true);
                foreach (string file in Directory.GetFiles(folder).Where(f => Path.GetFileName(f) != CfdRunLog.FileName)) File.Delete(file);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return NotDeleted; }
        }
        // The case is gone, so no start can use the folder between the hold and here.
        try
        {
            Directory.Delete(folder, recursive: true);
            for (string? up = Path.GetDirectoryName(folder); up is not null && up.Length > root.Length && !Directory.EnumerateFileSystemEntries(up).Any(); up = Path.GetDirectoryName(up))
                Directory.Delete(up);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return NotDeleted; }
        return null;
    }

    /// <summary>Every distinct distro and run key of <paramref name="runs"/>: a live process and a scan that failed each refuse.</summary>
    private static async Task<string?> RefusedByScanAsync(CfdDistroScan scan, IReadOnlyList<CfdLoggedRun> runs, CancellationToken ct)
    {
        foreach (var run in runs.DistinctBy(r => (r.Distro, r.RunKey)))
        {
            var seen = await ScanAsync(scan, run, ct).ConfigureAwait(false);
            if (seen.ScanFailed) return ScanFailed;
            if (!seen.Clean) return SolverLive;
        }
        return null;
    }

    internal static async Task<OrphanScanResult> ScanAsync(CfdDistroScan scan, CfdLoggedRun run, CancellationToken ct)
    {
        try { return await scan(run.Distro, run.RunKey, ct).ConfigureAwait(false); }
        catch (Exception e) when (e is not OperationCanceledException) { return new OrphanScanResult(run.RunKey, [], ScanFailed: true); }
    }

    /// <summary>One line for the status strip: the first finding, and how many more there are. Null when there is none.</summary>
    public static string? Line(IReadOnlyList<CfdRunFinding> found, string runsRoot)
    {
        ArgumentNullException.ThrowIfNull(found);
        return found.Count == 0 ? null : found[0].Text + (found.Count == 1 ? "" : string.Format(CultureInfo.InvariantCulture, MoreFormat, found.Count - 1, runsRoot));
    }

    internal static string InterruptedText(string folder, CfdLoggedRun run, OrphanScanResult scan) =>
        (run.UnconfirmedStep is { } step
            ? string.Format(CultureInfo.InvariantCulture, UnconfirmedFormat, Design(run), Time(run), step, folder)
            : string.Format(CultureInfo.InvariantCulture, InterruptedFormat, Design(run), Time(run), folder))
        + ScanText(scan);

    internal static string ScanText(OrphanScanResult scan) => scan.ScanFailed ? SolverUnknown : scan.Clean ? "" : SolverStillLives;

    internal static string UnusableText(CfdRunLogReading log) => string.Format(CultureInfo.InvariantCulture, UnusableFormat, log.CaseDirectory, log.Problem);

    internal static string Design(CfdLoggedRun run) => run.DesignName is { Length: > 0 } name ? string.Format(CultureInfo.InvariantCulture, NamedFormat, name) : NoName;

    internal static string Time(CfdLoggedRun run) => run.StartedAtUtc.UtcDateTime.ToString("yyyy-MM-dd HH:mm 'UTC'", CultureInfo.InvariantCulture);

    private const string
        NamedFormat = "a foil named \"{0}\" when the run started", NoName = "a foil with no name",                                                                                        // COPY-2016
        InterruptedFormat = "A CFD run of {0}, started {1}, was interrupted. Its files are in {2}.",                                                                                      // COPY-2017
        UnconfirmedFormat = "The end of a CFD run of {0}, started {1}, was not confirmed (step: {2}). Its files are in {3}.",                                                             // COPY-2018
        SolverStillLives = " A process of this run is still alive in the solver's Linux system.", SolverUnknown = " Whether a process of this run is still alive could not be checked.",   // COPY-2019
        UnusableFormat = "The run log in {0} cannot be used: {1}. The folder is kept.",                                                                                                   // COPY-2020
        AbsentFormat = "A CFD run of {0}, started {1}: finished, absent from this project. Its files are in {2}.",                                                                        // COPY-2021
        MoreFormat = " And {0} more under {1}.",                                                                                                                                         // COPY-2038
        NoSuchRun = "No run log under this runs folder has that run or folder.", ManyFolders = "More than one folder has that name. Give the run id.",                                    // COPY-2022
        InUse = "The folder is in use by a run or another program. Nothing was changed.", AlreadyClosed = "The run is closed already.",                                                   // COPY-2023
        CannotClose = "The run log cannot take another line, so the run cannot be closed. Try --delete.",                                                                            // COPY-2024
        ScanFailed = "The solver's Linux system could not be checked for a process of this run. Nothing was changed. If that system is gone for good, remove the folder by hand.",                                                                    // COPY-2025
        SolverLive = "A process of this run is still alive in the solver's Linux system. Nothing was changed.",                                                                           // COPY-2026
        NewerRefused = "A later version of the program wrote this run log. Use that version. Nothing was changed.",                                                                       // COPY-2027
        DamagedRefused = "The run log is damaged, so it does not say where every run of this folder was started. Nothing was changed. When you are sure that no solver runs for the folder, remove it by hand.",                                                   // COPY-2028
        HoldsAnother = "Another run's folder is inside this one. Nothing was changed. Delete that one first.",                                                                            // COPY-2042
        EndedRefused = "The run has finished. Its folder is under the normal size rule and is not deleted here.",                                                                         // COPY-2029
        NotDeleted = "Not every file could be deleted. The run log is kept until they are; try again.", NotWritten = "The run log could not be written. Nothing was closed.";             // COPY-2030
}
