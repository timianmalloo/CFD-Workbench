using System.Globalization;
using CfdWorkbench.Core;

namespace CfdWorkbench.Analysis.CfdRun;

/// <summary>
/// The gate every start under one runs root goes through, one at a time (FR-212, Ruling 414 D4): it looks for a run that goes on there, and
/// is held until the new run owns its own log, so two starts never both see an empty root. The file records nothing. Its lock is taken
/// before a case's, never after. Two different runs roots do not see each other (G-07). A run of this very process is let be: the app itself
/// says what may run beside what (the Run area and Studio refuse a second solve, the guided 2D check may run beside one).
/// </summary>
internal sealed class CfdStartGate : IDisposable
{
    public const string FileName = "cfdw-start.lock", BusyCode = "CFD-SOLVE-BUSY";

    private const int Tries = 50, Looks = 10;
    private static readonly TimeSpan Pause = TimeSpan.FromMilliseconds(100);
    private readonly FileStream stream;

    private CfdStartGate(FileStream stream) => this.stream = stream;

    /// <summary>
    /// The held gate, or a refusal that names what is in the way: another program's run in flight, a run log that cannot be read or
    /// does not say where its runs were started, or an interrupted run, or one of a damaged log, with a process that lives or could not be looked for.
    /// Nothing is scanned for when every run is over.
    /// </summary>
    public static async Task<CfdStartGate> EnterAsync(string runsRoot, CfdDistroScan scan, CancellationToken ct)
    {
        Directory.CreateDirectory(runsRoot);
        var gate = new CfdStartGate(await OpenAsync(Path.Combine(runsRoot, FileName), ct).ConfigureAwait(false));
        try
        {
            foreach (string folder in CfdRunLog.CaseFolders(runsRoot))
            {
                var log = CfdRunLog.Read(folder);
                if (log.State == CfdRunLogState.InFlight && CfdRunLogHold.IsRunHere(folder)) continue;
                // An act on the folder (a trim, a close) owns the log for a moment only; a run owns it to its end. A foreign hold is waited out in the read itself.
                for (int look = 1; look < Looks && log.State == CfdRunLogState.InFlight; look++)
                {
                    await Task.Delay(Pause, ct).ConfigureAwait(false);
                    log = CfdRunLog.Read(folder);
                }
                if (log.State == CfdRunLogState.InFlight)
                    throw Busy(log.Runs.LastOrDefault(r => r.Interrupted) is { } going
                        ? string.Format(CultureInfo.InvariantCulture, RunGoesOnFormat, CfdRunRecovery.Design(going), CfdRunRecovery.Time(going), folder)
                        : string.Format(CultureInfo.InvariantCulture, FolderInUseFormat, folder));
                if (log.State == CfdRunLogState.CannotTell) throw Busy(string.Format(CultureInfo.InvariantCulture, FolderInUseFormat, folder));
                if (log is { State: CfdRunLogState.Newer } or { State: CfdRunLogState.Damaged, Places: null })
                    throw Busy(string.Format(CultureInfo.InvariantCulture, PlaceUnknownFormat, folder, log.Problem));
                bool damaged = log.State == CfdRunLogState.Damaged;
                foreach (var run in damaged ? log.Places! : log.Runs.Where(r => log.State == CfdRunLogState.Interrupted && r.Interrupted))
                {
                    var seen = await CfdRunRecovery.ScanAsync(scan, run, ct).ConfigureAwait(false);
                    if (!seen.Clean)
                        throw Busy((damaged ? CfdRunRecovery.UnusableText(log) + CfdRunRecovery.ScanText(seen) : CfdRunRecovery.InterruptedText(folder, run, seen))
                            + string.Format(CultureInfo.InvariantCulture, seen.ScanFailed ? LookAgainWhenItAnswersFormat : LookAgainWhenItEndedFormat, runsRoot));
                }
            }
            return gate;
        }
        catch { gate.Dispose(); throw; }
    }

    private static async Task<FileStream> OpenAsync(string path, CancellationToken ct)
    {
        for (int i = 1; ; i++)
        {
            try { return new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1); }
            catch (IOException) when (i < Tries) { await Task.Delay(Pause, ct).ConfigureAwait(false); }
            catch (IOException) { throw Busy(AnotherStart); }
        }
    }

    private static ContractError Busy(string reason) => new(BusyCode, reason);

    private const string
        RunGoesOnFormat = "Another CFD run goes on: {0}, started {1}, in {2}. Nothing was started. Wait until it has ended, or stop it.",   // COPY-2032
        FolderInUseFormat = "The run log in {0} is in use or cannot be read, so a run may go on there. Nothing was started. Close the program that uses it and start again. If it still cannot be read and you are sure that no solver runs there, remove the folder by hand.",               // COPY-2033
        LookAgainWhenItEndedFormat = " Nothing was started. Start again when that process has ended: each start looks for it first. On the command line, cfd-run interrupted --runs \"{0}\" lists the run and can close or delete it.",   // COPY-2034, after COPY-2017 to 2019
        LookAgainWhenItAnswersFormat = " Nothing was started. Open Solver setup and check the solver, then start again: each start looks for the process first. On the command line, cfd-run interrupted --runs \"{0}\" lists the run and can close or delete it. If that system is gone for good, remove the folder by hand.",   // COPY-2037, after COPY-2017 to 2019
        PlaceUnknownFormat = "The run log in {0} cannot be used: {1}. A solver may still run there, so nothing was started. When you are sure that none does, remove the folder by hand and start again.",   // COPY-2039
        AnotherStart = "Another start is being checked in this runs folder. Nothing was started. Try again in a minute.";                    // COPY-2035

    public void Dispose() => stream.Dispose();
}
