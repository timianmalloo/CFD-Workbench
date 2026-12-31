namespace CfdWorkbench.Core.SolverSetup;

public enum WslState
{
    /// <summary>WSL has to be turned on (step 1).</summary>
    Off,
    /// <summary>WSL was turned on and Windows has not restarted since.</summary>
    RestartNeeded,
    /// <summary>WSL can import and run a WSL 2 Linux.</summary>
    Ready
}

/// <summary>
/// The one rule for whether WSL can be used (SETUP r1, docs/design/setup-resilience.md): the window, the executor and the read-only check
/// all ask it. It reads no text of WSL's, which WSL translates, and not WSL's default version, which setup never uses: it imports with
/// <c>--version 2</c> and then checks the version of the Linux it made.
/// </summary>
public static class WslReadiness
{
    /// <summary>
    /// A false Ready costs a 388 MB download and an import error, so between the install and the restart the answer is RestartNeeded
    /// whatever WSL prints: setup's own note (the latest "needs a restart" of step 1 or of the restart step) holds until Windows has
    /// started again after it.
    /// </summary>
    public static WslState Judge(string routeId, HostSurveyFact survey, IReadOnlyList<SetupFactEnvelope> facts)
    {
        ArgumentNullException.ThrowIfNull(survey);
        ArgumentNullException.ThrowIfNull(facts);
        bool answers = survey.WslAvailable == true;
        bool hasWsl2Linux = survey.WslDistros.Any(d => d.Version >= 2);

        if (RestartNotedAt(routeId, facts) is { } notedAt)
        {
            // A fact stored before the start time was recorded: the older signs decide, as they did then.
            bool restarted = survey.LastBootUtc is { } boot
                ? boot > notedAt
                : answers && (survey.RebootPending != true || hasWsl2Linux);
            if (!restarted) return WslState.RestartNeeded;
        }
        // No note: WSL may have been turned on by hand and not restarted. Windows' pending sign tells, unless a WSL 2 Linux is there, which
        // only a working WSL made. The sign can stay for ever, so it asks for one restart: the note of that restart then answers above.
        // simplify: with an old, answered note the pending sign is not read again. Ceiling: WSL removed and turned on again by hand, not
        // restarted, on a computer setup once prepared; the import then fails. Upgrade when that is seen.
        else if (answers && survey.RebootPending == true && !hasWsl2Linux)
            return WslState.RestartNeeded;

        // Not known (an older fact, an unreadable registry) counts as installed, so a computer that works today keeps working.
        return answers && survey.VirtualMachineService != false ? WslState.Ready : WslState.Off;
    }

    private static DateTimeOffset? RestartNotedAt(string routeId, IReadOnlyList<SetupFactEnvelope> facts)
    {
        for (int i = facts.Count - 1; i >= 0; i--)
        {
            if (facts[i].Kind == SetupFactEnvelope.KindStep &&
                facts[i].Step is { Outcome: StepOutcome.NeedsRestart, StepId: "wsl.enable" or "os.restart" } step &&
                string.Equals(step.RouteId, routeId, StringComparison.Ordinal))
                return step.EndedUtc ?? step.StartedUtc;
        }
        return null;
    }
}
