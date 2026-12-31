using System.Diagnostics;

namespace CfdWorkbench.Analysis.SolverSetup;

/// <summary>
/// What a person who looks on waits for, in one line, and how to try it anew without ending the step (null: only Stop). Nothing a person
/// can see waiting is ended by a clock (the product owner, 2026-12-31): the line says what is awaited and for how long, and the person
/// stops it. A time limit is left only where nobody can see the wait.
/// </summary>
public sealed record SetupWait(string Text, Action? TryAgain = null);

/// <summary>
/// When a wait is said, how often its seconds are counted on, how often a held package lock is tried, and the one limit of a silent
/// download that nobody watches.
/// </summary>
public sealed record SetupPace(TimeSpan SaidAfter, TimeSpan Tick, TimeSpan LockPoll, TimeSpan UnseenSilence)
{
    public static SetupPace Normal { get; } = new(TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(60));
}

internal static class WatchedWait
{
    /// <summary>Awaits <paramref name="work"/> and, with a watcher, says every tick how long it has taken; a null line says that it is over.</summary>
    public static async Task<T> RunAsync<T>(Task<T> work, Func<int, string> text, IProgress<SetupWait?>? watcher, SetupPace pace)
    {
        if (watcher is null) return await work.ConfigureAwait(false);
        var clock = Stopwatch.StartNew();
        bool said = false;
        while (await Task.WhenAny(work, Task.Delay(pace.Tick)).ConfigureAwait(false) != work)
        {
            if (clock.Elapsed < pace.SaidAfter) continue;
            watcher.Report(new SetupWait(text((int)clock.Elapsed.TotalSeconds)));
            said = true;
        }
        if (said) watcher.Report(null);
        return await work.ConfigureAwait(false);
    }
}
