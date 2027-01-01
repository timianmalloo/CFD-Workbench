namespace CfdWorkbench.Core.SolverSetup;

public enum WslState
{
    /// <summary>WSL, or the part of Windows it runs on, has to be turned on (step 1).</summary>
    Off,
    /// <summary>WSL gave no answer, so nobody knows whether it is on. It is never treated as off: that would ask for a needless prompt.</summary>
    NoAnswer,
    /// <summary>Windows has to restart before WSL can be used.</summary>
    RestartNeeded,
    /// <summary>WSL can import and run a WSL 2 Linux.</summary>
    Ready
}

/// <summary>
/// The one rule for whether WSL can be used (SETUP r1, docs/design/setup-resilience.md): the window, the executor and the read-only check
/// all ask it. It reads no text of WSL's, which WSL translates; not WSL's default version, which setup never uses (it imports with
/// <c>--version 2</c> and then checks the Linux it made); and no clock, which can be changed: whether Windows has restarted is told by
/// Windows' own boot number, together with a second sign.
/// </summary>
public static class WslReadiness
{
    /// <summary>
    /// A false Ready costs a 388 MB download and an import error, so between the install and the restart the answer is RestartNeeded
    /// whatever WSL prints: setup's note (the latest "needs a restart") holds for as long as the boot it was written in.
    /// </summary>
    public static WslState Judge(string routeId, HostSurveyFact survey, IReadOnlyList<SetupFactEnvelope> facts)
    {
        ArgumentNullException.ThrowIfNull(survey);
        ArgumentNullException.ThrowIfNull(facts);
        bool answers = survey.WslAvailable == true;
        // WSL may have been turned on by hand and not restarted; Windows' pending sign tells. A WSL 2 Linux is made only by a working WSL.
        bool signAsks = answers && survey.RebootPending == true && !survey.WslDistros.Any(d => d.Version >= 2);

        int at = LatestNote(routeId, facts);
        if (at < 0)
        {
            if (signAsks) return WslState.RestartNeeded;
        }
        else if (facts[at].Step!.BootId is { } noted && survey.BootId is not null)
        {
            if (!Restarted(facts, at, noted, survey)) return WslState.RestartNeeded;
            // The sign can stay for ever, so it gets one restart: it asks again only after a look at which it was gone.
            if (signAsks && SignWasGoneAfter(facts, at, noted)) return WslState.RestartNeeded;
        }
        // A note or a survey stored before the boot number was recorded: the signs decide, as they did then.
        else if (!answers || signAsks)
            return WslState.RestartNeeded;

        if (survey.WslAvailable is null) return WslState.NoAnswer;
        // Not known (an older fact, an unreadable registry) counts as installed, so a computer that works today keeps working.
        return answers && survey.VirtualMachineService != false ? WslState.Ready : WslState.Off;
    }

    /// <summary>Whether the restart this survey asks for has its note already, so that showing the screen again writes no second one.</summary>
    public static bool RestartIsNoted(string routeId, HostSurveyFact survey, IReadOnlyList<SetupFactEnvelope> facts)
    {
        ArgumentNullException.ThrowIfNull(survey);
        int at = LatestNote(routeId, facts);
        return at >= 0 && facts[at].Step!.BootId == survey.BootId;
    }

    /// <summary>
    /// Whether Windows has restarted since the note. Another boot number alone does not prove it: it is not shown yet that a shutdown with
    /// fast startup keeps the number. So a look since then must also have found that Windows waits for no restart, or that Windows had
    /// been running for a shorter time than it already had in the boot of the note, which fast startup, sleep and hibernation do not do.
    /// Where neither shows, setup asks once more: that delays, and never passes over a restart that is still to come.
    /// </summary>
    private static bool Restarted(IReadOnlyList<SetupFactEnvelope> facts, int at, long noted, HostSurveyFact survey)
    {
        long? ran = facts.Where(f => f.Kind == SetupFactEnvelope.KindSurvey && f.Survey?.BootId == noted).Max(f => f.Survey!.UptimeMs);
        bool Shows(HostSurveyFact look) => look.BootId is { } boot && boot != noted &&
            (look.RebootPending == false || (look.UptimeMs is { } up && ran is { } before && up < before));
        return Shows(survey) || facts.Skip(at + 1).Any(f => f is { Kind: SetupFactEnvelope.KindSurvey, Survey: { } look } && Shows(look));
    }

    private static bool SignWasGoneAfter(IReadOnlyList<SetupFactEnvelope> facts, int at, long noted)
    {
        for (int i = at + 1; i < facts.Count; i++)
            if (facts[i] is { Kind: SetupFactEnvelope.KindSurvey, Survey: { RebootPending: false } seen } && seen.BootId != noted)
                return true;
        return false;
    }

    private static int LatestNote(string routeId, IReadOnlyList<SetupFactEnvelope> facts)
    {
        for (int i = facts.Count - 1; i >= 0; i--)
            if (facts[i] is { Kind: SetupFactEnvelope.KindStep, Step: { Outcome: StepOutcome.NeedsRestart, StepId: "wsl.enable" or "os.restart" } step } &&
                string.Equals(step.RouteId, routeId, StringComparison.Ordinal))
                return i;
        return -1;
    }
}
