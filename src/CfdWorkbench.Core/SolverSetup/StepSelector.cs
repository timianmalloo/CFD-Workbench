namespace CfdWorkbench.Core.SolverSetup;

/// <summary>WSL's registration id of a Linux as read this moment. Without <paramref name="CanTell"/> the read failed; a null
/// <paramref name="Id"/> with it means that no Linux of that name is there.</summary>
public readonly record struct RegistrationNow(bool CanTell, string? Id);

/// <summary>Reads the registration of the Linux of this name now: one read of the registry, which starts no WSL.</summary>
public delegate RegistrationNow ReadRegistration(string linux);

/// <summary>See <see cref="StepSelector.JudgeStoredTest"/>.</summary>
public enum StoredTest { Stands, HasToRunAgain, LinuxGone, CannotTell }

/// <summary>
/// Pure zero-I/O step selector and state derivation (docs/design/guided-solver-setup.md §2 &amp; §5).
/// Enforces R1-R5, one-step-at-a-time invariant, resume = re-derivation (SETUP-05),
/// existing-install Type-2 identity acceptance (DR-SEC-1 A, SETUP-07), and Ready from BackendCheck facts only (SETUP-08).
/// </summary>
public static class StepSelector
{
    public static (RouteDefinition? Route, string? BlockerCauseCode) RecommendRoute(HostSurveyFact survey)
    {
        if (survey.Os == SetupOs.Windows)
        {
            if (survey.OsBuild < 19041) return (null, "win.build-too-old");
            return (RouteCatalogue.GetRoute(RouteCatalogue.WinWslOpenFoamId), null);
        }

        return (null, "unknown");
    }

    public static IReadOnlyList<RouteDefinition> AvailableRoutes(HostSurveyFact survey)
    {
        var list = new List<RouteDefinition>();
        foreach (var route in RouteCatalogue.AllRoutes)
        {
            if (route.Os != survey.Os) continue;
            if (!route.SupportedArches.Contains(survey.Arch)) continue;
            if (survey.OsBuild < route.MinOsBuild) continue;
            list.Add(route);
        }
        return list;
    }

    /// <summary>Finds open <see cref="StepOutcome.Started"/> attempts with no subsequent terminal fact.</summary>
    public static IReadOnlyList<EnvironmentStepFact> FindOpenAttempts(IReadOnlyList<SetupFactEnvelope> facts, string? sessionId = null)
    {
        var open = new Dictionary<(string Session, string Step, DateTimeOffset Started), EnvironmentStepFact>();
        foreach (var env in facts)
        {
            if (env.Kind != SetupFactEnvelope.KindStep || env.Step is not { } step) continue;
            if (sessionId is not null && !string.Equals(step.SessionId, sessionId, StringComparison.Ordinal)) continue;
            var key = (step.SessionId, step.StepId, step.StartedUtc);
            if (step.Outcome == StepOutcome.Started)
                open[key] = step;
            else
                open.Remove(key);
        }
        return open.Values.OrderBy(s => s.StartedUtc).ToArray();
    }

    /// <summary>Produces closing <see cref="StepOutcome.Interrupted"/> facts for every open attempt (SETUP-05).</summary>
    public static IReadOnlyList<SetupFactEnvelope> CloseInterrupted(IReadOnlyList<SetupFactEnvelope> facts, DateTimeOffset closedAtUtc)
    {
        var open = FindOpenAttempts(facts);
        if (open.Count == 0) return [];
        var closed = new List<SetupFactEnvelope>(open.Count);
        foreach (var attempt in open)
        {
            long elapsed = Math.Max(0L, (long)(closedAtUtc - attempt.StartedUtc).TotalMilliseconds);
            var closedStep = attempt with
            {
                FactId = attempt.FactId + "-interrupted",
                EndedUtc = closedAtUtc,
                Outcome = StepOutcome.Interrupted,
                DurationMs = elapsed
            };
            closed.Add(SetupFactEnvelope.ForStep(closedStep));
        }
        return closed;
    }

    /// <summary>
    /// Pure allowed-next derivation. Enforces the one-step-at-a-time invariant: returns empty whenever an open
    /// <see cref="StepOutcome.Started"/> attempt exists for this session.
    /// </summary>
    public static IReadOnlyList<string> AllowedNext(
        RouteDefinition route,
        HostSurveyFact? survey,
        IReadOnlyList<SetupFactEnvelope> facts, ReadRegistration now,
        string? sessionId = null)
    {
        if (FindOpenAttempts(facts, sessionId).Count > 0)
            return [];

        if (survey is null)
            return [route.Steps[0].Id];

        if (survey.Os != route.Os || !route.SupportedArches.Contains(survey.Arch) || survey.OsBuild < route.MinOsBuild)
            return [];

        var allowed = new List<string>();
        var rails = ComputeRailsStepId(route, survey, facts, now, sessionId);
        if (rails is not null)
            allowed.Add(rails);

        // Include reversible undo steps ONLY for artifacts that a setup EnvironmentStepFact actually placed
        // (never for pre-existing user installs, §3.4 / F7a-10).
        foreach (string undoId in route.UndoStepIds)
        {
            if (CanOfferUndo(route, undoId, facts) && !allowed.Contains(undoId, StringComparer.Ordinal))
                allowed.Add(undoId);
        }

        return allowed;
    }

    /// <summary>First non-undo step in <see cref="AllowedNext"/> whose done-check is false (R1, R5).</summary>
    public static string? RailsNext(
        RouteDefinition route,
        HostSurveyFact? survey,
        IReadOnlyList<SetupFactEnvelope> facts, ReadRegistration now,
        string? sessionId = null)
    {
        if (FindOpenAttempts(facts, sessionId).Count > 0)
            return null;
        if (survey is null)
            return route.Steps[0].Id;
        if (survey.Os != route.Os || !route.SupportedArches.Contains(survey.Arch) || survey.OsBuild < route.MinOsBuild)
            return null;
        return ComputeRailsStepId(route, survey, facts, now, sessionId);
    }

    /// <summary>
    /// Ready is strictly derived from passing Identify + Smoke <see cref="BackendCheckFact"/> facts (R4, SETUP-08, M2).
    /// No stored boolean or user action can ever set Ready.
    /// </summary>
    public static bool IsReady(RouteDefinition route, IReadOnlyList<SetupFactEnvelope> facts, ReadRegistration now)
    {
        if (route.Id == RouteCatalogue.WinWslOpenFoamId && LatestLookCouldNotConfirm(facts)) return false;
        var (identify, smoke) = LatestChecks(route.Id, facts);
        if (identify is null || smoke is null) return false;
        if (!identify.Passed || !smoke.Passed) return false;
        if (!string.Equals(identify.InstallIdentitySha256, smoke.InstallIdentitySha256, StringComparison.Ordinal))
            return false;
        if (smoke.InstallRoot.StartsWith(LinuxRoot, StringComparison.Ordinal) && !OneRegistration(identify.Registration, smoke.Registration))
            return false;
        // A test of the WSL solver that names no Linux is a damaged record.
        if (route.Id == RouteCatalogue.WinWslOpenFoamId && !smoke.InstallRoot.StartsWith(LinuxRoot, StringComparison.Ordinal)) return false;
        if (!smoke.OutputFilesPresent) return false;

        bool hasValidAcceptance = HasMatchingAcceptance(route.Id, smoke.InstallIdentitySha256, facts);

        if (string.Equals(route.BackendName, "OpenFOAM", StringComparison.Ordinal))
        {
            if (!string.Equals(smoke.BannerStatus, "Disallowing", StringComparison.Ordinal))
                return false;
            if (!smoke.VerifiedInstall && !hasValidAcceptance)
                return false;
            if (smoke.VerifiedInstall && !string.IsNullOrEmpty(route.ExpectedBuildId) &&
                !string.Equals(smoke.BuildId, route.ExpectedBuildId, StringComparison.Ordinal))
                return false;
        }
        else if (!smoke.VerifiedInstall && !hasValidAcceptance)
        {
            return false;
        }

        if (route.SmokeScalarReference is { } reference && route.SmokeRelativeTolerance is { } tol)
        {
            if (smoke.SmokeScalarValue is not { } observed || !double.IsFinite(observed))
                return false;
            double denom = Math.Max(Math.Abs(reference), 1e-12);
            if (Math.Abs(observed - reference) / denom > tol)
                return false;
        }

        // Asked last: WSL's registry is read only when everything on record says Ready.
        if (smoke.InstallRoot.StartsWith(LinuxRoot, StringComparison.Ordinal))
        {
            var there = now(smoke.InstallRoot[LinuxRoot.Length..]);
            if (!there.CanTell || !OneRegistration(smoke.Registration, there.Id)) return false;
        }

        return true;
    }

    /// <summary>
    /// The one rule about WSL's registration id: two things are about the very same Linux only when both carry an id and it is the same
    /// one. An id that is missing or cannot be read proves nothing. Asked for the start against the test (<see cref="IsReady"/>, the
    /// executor when it keeps a test) and for a stored check against what is there now (<see cref="LatestChecks"/>).
    /// </summary>
    public static bool OneRegistration(string? first, string? second) => first is not null && first == second;

    /// <summary>
    /// What the newest test of the WSL solver on record is worth at this moment: it stands, it has to be run again (it ran in another
    /// Linux than the one that is there now, in one that is gone, or does not say which), or nobody can tell. With no passed test on
    /// record there is nothing to say, and it stands.
    /// </summary>
    public static StoredTest JudgeStoredTest(IReadOnlyList<SetupFactEnvelope> facts, ReadRegistration now)
    {
        const string route = RouteCatalogue.WinWslOpenFoamId;
        int voidedThrough = LastUndoIndex(route, VoidingUndoStep(route, "smoke.openfoam"), facts);
        for (int i = facts.Count - 1; i > voidedThrough; i--)
        {
            if (facts[i] is not { Kind: SetupFactEnvelope.KindCheck, Check: { Kind: BackendCheckKind.Smoke, RouteId: route } smoke }) continue;
            if (!smoke.Passed || !smoke.InstallRoot.StartsWith(LinuxRoot, StringComparison.Ordinal)) break;
            var there = now(smoke.InstallRoot[LinuxRoot.Length..]);
            if (!there.CanTell) return StoredTest.CannotTell;
            if (there.Id is null) return StoredTest.LinuxGone;
            return OneRegistration(smoke.Registration, there.Id) ? StoredTest.Stands : StoredTest.HasToRunAgain;
        }
        return StoredTest.Stands;
    }

    public static SetupSessionState DeriveSessionState(
        RouteDefinition? route,
        HostSurveyFact? survey,
        IReadOnlyList<SetupFactEnvelope> facts, ReadRegistration now,
        string? sessionId = null)
    {
        var latestSurvey = survey ?? LatestSurvey(facts);
        var openAttempts = FindOpenAttempts(facts, sessionId);
        bool hasOpen = openAttempts.Count > 0;
        bool resumed = facts.Any(f =>
            f.Kind == SetupFactEnvelope.KindStep &&
            f.Step is { Outcome: StepOutcome.Interrupted } s &&
            (sessionId is null || s.SessionId == sessionId));

        if (route is null)
        {
            if (latestSurvey is not null)
            {
                var (rec, blocker) = RecommendRoute(latestSurvey);
                if (rec is null)
                {
                    var cause = RouteCatalogue.GetCause(blocker);
                    return new SetupSessionState(
                        sessionId, null, SetupScreenKind.NoRoute, [], null, null, hasOpen, resumed,
                        false, false, cause.Code, cause.Summary, cause.NextStep, 0, 0, null, cause.Code);
                }
            }
            return new SetupSessionState(
                sessionId, null, SetupScreenKind.RouteSelection, [], null, null, hasOpen, resumed,
                false, false, null, null, null, 0, 0, null, null);
        }

        if (latestSurvey is not null &&
            (latestSurvey.Os != route.Os || !route.SupportedArches.Contains(latestSurvey.Arch) || latestSurvey.OsBuild < route.MinOsBuild))
        {
            string blocker = latestSurvey.Os == SetupOs.Windows && latestSurvey.OsBuild < 19041 ? "win.build-too-old" : "unknown";
            var cause = RouteCatalogue.GetCause(blocker);
            return new SetupSessionState(
                sessionId, route.Id, SetupScreenKind.NoRoute, [], null, null, hasOpen, resumed,
                false, false, cause.Code, cause.Summary, cause.NextStep, 0, route.Steps.Count, null, cause.Code);
        }

        bool ready = IsReady(route, facts, now);
        var (_, latestSmoke) = LatestChecks(route.Id, facts);
        bool verified = latestSmoke?.VerifiedInstall ?? false;
        int totalSteps = route.Steps.Count;
        int completedSteps = latestSurvey is null
            ? 0
            : route.Steps.Count(step => IsStepDone(route, step.Id, latestSurvey, facts, now, sessionId));

        if (ready)
        {
            return new SetupSessionState(
                sessionId, route.Id, SetupScreenKind.Ready,
                AllowedNext(route, latestSurvey, facts, now, sessionId),
                null, null, false, resumed, true, verified,
                null, null, null, totalSteps, totalSteps, 1.0, null);
        }

        var allowed = AllowedNext(route, latestSurvey, facts, now, sessionId);
        string? rails = RailsNext(route, latestSurvey, facts, now, sessionId);

        if (hasOpen)
        {
            var open = openAttempts[^1];
            var openDef = route.Steps.FirstOrDefault(s => s.Id == open.StepId);
            var screen = openDef?.Kind == StepKind.OsHandoff ? SetupScreenKind.WaitingForOs : SetupScreenKind.Running;
            return new SetupSessionState(
                sessionId, route.Id, screen, [], null, open.StepId, true, resumed,
                false, false, null, null, null, completedSteps, totalSteps, null, null);
        }

        // No answer from WSL: say so at once, before a step is offered that would ask Windows for what may already be on.
        if (route.Id == RouteCatalogue.WinWslOpenFoamId && latestSurvey is not null &&
            WslReadiness.Judge(route.Id, latestSurvey, facts) == WslState.NoAnswer)
        {
            var silent = RouteCatalogue.GetCause("wsl.no-answer");
            return new SetupSessionState(
                sessionId, route.Id, SetupScreenKind.FailedKnown, allowed, rails, rails,
                false, resumed, false, false, silent.Code, silent.Summary, silent.NextStep, completedSteps, totalSteps, null, null);
        }

        // Check for existing unverified install awaiting decision (DR-SEC-1 A).
        var existing = FindSupportedExistingInstall(route, latestSurvey);
        if (existing is { MatchesPin: false } && !HasMatchingAcceptance(route.Id, existing.InstallIdentitySha256, facts))
        {
            // Only show ExistingUnverified if the user hasn't already started downloading the tested build.
            bool downloadedTested = HasStepSucceeded(route.Id, "of.install", facts, sessionId) ||
                                    HasStepSucceeded(route.Id, "su2.download", facts, sessionId);
            if (!downloadedTested)
            {
                return new SetupSessionState(
                    sessionId, route.Id, SetupScreenKind.ExistingUnverified, allowed, rails, rails,
                    false, resumed, false, false, null, null, null, completedSteps, totalSteps, null, null);
            }
        }

        if (rails == "os.restart")
        {
            return new SetupSessionState(
                sessionId, route.Id, SetupScreenKind.NeedsRestart, allowed, rails, rails,
                false, resumed, false, false, null, null, null, completedSteps, totalSteps, null, null);
        }

        // The latest failed step of this route and session, until the computer is looked at again: a newer survey offers the step anew.
        var lastStep = LatestStepSinceSurvey(route.Id, facts, sessionId);
        if (lastStep is { Outcome: StepOutcome.Failed or StepOutcome.Refused or StepOutcome.Declined })
        {
            string code = string.IsNullOrWhiteSpace(lastStep.CauseCode) ? "unknown" : lastStep.CauseCode;
            var cause = RouteCatalogue.GetCause(code);
            var screen = code == "unknown" ? SetupScreenKind.FailedUnknown : SetupScreenKind.FailedKnown;
            return new SetupSessionState(
                sessionId, route.Id, screen, allowed, rails, lastStep.StepId,
                false, resumed, false, false, cause.Code, cause.Summary, cause.NextStep,
                completedSteps, totalSteps, null, null);
        }

        if (existing is { MatchesPin: true } && completedSteps <= 2)
        {
            return new SetupSessionState(
                sessionId, route.Id, SetupScreenKind.ExistingMatching, allowed, rails, rails,
                false, resumed, false, true, null, null, null, completedSteps, totalSteps, null, null);
        }

        return new SetupSessionState(
            sessionId, route.Id, SetupScreenKind.StepReady, allowed, rails, rails,
            false, resumed, false, verified, null, null, null, completedSteps, totalSteps, null, null);
    }

    public static SolverStatusSummary DeriveSolverStatus(
        RouteDefinition? route,
        HostSurveyFact? survey,
        IReadOnlyList<SetupFactEnvelope> facts, ReadRegistration now,
        string? sessionId = null)
    {
        if (route is null)
        {
            // Check if any route already has Ready derived from BackendCheck facts.
            foreach (var candidate in RouteCatalogue.AllRoutes)
            {
                if (IsReady(candidate, facts, now))
                {
                    var (_, smoke) = LatestChecks(candidate.Id, facts);
                    return new SolverStatusSummary(
                        SolverReadiness.Ready, "Solver: Ready",
                        candidate.BackendName, candidate.BackendVersion, smoke?.BuildId,
                        smoke?.VerifiedInstall ?? false, null, null, null,
                        smoke?.AtUtc, smoke?.DurationMs, null);
                }
            }
            return new SolverStatusSummary(
                SolverReadiness.NotSetUp, "Solver: not set up",
                null, null, null, false, null, null, null, null, null, null);
        }

        var state = DeriveSessionState(route, survey, facts, now, sessionId);
        if (state.Ready)
        {
            var (_, smoke) = LatestChecks(route.Id, facts);
            return new SolverStatusSummary(
                SolverReadiness.Ready, "Solver: Ready",
                route.BackendName, route.BackendVersion, smoke?.BuildId,
                smoke?.VerifiedInstall ?? false, null, null, null,
                smoke?.AtUtc, smoke?.DurationMs, null);
        }

        if (state.Screen == SetupScreenKind.NoRoute)
        {
            return new SolverStatusSummary(
                SolverReadiness.Blocked, "Solver: blocked",
                route.BackendName, route.BackendVersion, null, false,
                null, null, null, null, null, state.CauseSummary);
        }

        if (state.Screen == SetupScreenKind.NeedsRestart)
        {
            return new SolverStatusSummary(
                SolverReadiness.NeedsRestart, "Solver: restart needed",
                route.BackendName, route.BackendVersion, null, false,
                Math.Min(state.CompletedSteps + 1, state.TotalSteps), state.TotalSteps, null,
                null, null, "Restart needed to finish turning on WSL.");
        }

        if (state.Screen == SetupScreenKind.ExistingUnverified)
        {
            return new SolverStatusSummary(
                SolverReadiness.ExistingUnverified, "Solver: decide",
                route.BackendName, route.BackendVersion, null, false,
                1, state.TotalSteps, null, null, null, "Existing install does not match the tested build.");
        }

        if (state.Screen is SetupScreenKind.FailedKnown or SetupScreenKind.FailedUnknown)
        {
            return new SolverStatusSummary(
                SolverReadiness.NotReady, "Solver: not ready",
                route.BackendName, route.BackendVersion, null, false,
                Math.Min(state.CompletedSteps + 1, state.TotalSteps), state.TotalSteps, null,
                null, null, state.CauseSummary);
        }

        bool hasSetupActivity = facts.Any(f =>
            f.Kind is SetupFactEnvelope.KindStep or SetupFactEnvelope.KindConsent or SetupFactEnvelope.KindAcceptance);
        if (!hasSetupActivity)
        {
            return new SolverStatusSummary(
                SolverReadiness.NotSetUp, "Solver: not set up",
                route.BackendName, route.BackendVersion, null, false, null, null, null, null, null, null);
        }

        int stepNum = Math.Clamp(state.CompletedSteps + 1, 1, Math.Max(1, state.TotalSteps));
        string label = state.TotalSteps > 0 ? $"Solver: step {stepNum} of {state.TotalSteps}" : "Solver: not set up";
        return new SolverStatusSummary(
            SolverReadiness.SettingUp, label,
            route.BackendName, route.BackendVersion, null, false,
            stepNum, state.TotalSteps, state.ProgressFraction, null, null, null);
    }

    private static string? ComputeRailsStepId(
        RouteDefinition route,
        HostSurveyFact survey,
        IReadOnlyList<SetupFactEnvelope> facts, ReadRegistration now,
        string? sessionId)
    {
        foreach (var step in route.Steps)
        {
            if (!IsStepDone(route, step.Id, survey, facts, now, sessionId))
                return step.Id;
        }
        return null;
    }

    public static bool IsStepDone(
        RouteDefinition route,
        string stepId,
        HostSurveyFact survey,
        IReadOnlyList<SetupFactEnvelope> facts, ReadRegistration now,
        string? sessionId)
    {
        if (stepId is "survey.win")
            return true;

        var existing = FindSupportedExistingInstall(route, survey);
        bool existingUsable = existing is not null &&
            (existing.MatchesPin || HasMatchingAcceptance(route.Id, existing.InstallIdentitySha256, facts));

        if (route.Id == RouteCatalogue.WinWslOpenFoamId)
        {
            if (stepId == "wsl.enable") return WslReadiness.Judge(route.Id, survey, facts) is WslState.Ready or WslState.RestartNeeded;
            if (stepId == "os.restart") return WslReadiness.Judge(route.Id, survey, facts) == WslState.Ready;
            if (stepId is "wsl.base.download" or "wsl.base.import")
            {
                // Any distro a run would use counts as imported, so a hand-installed -arm64 one is never imported again (Ruling 339).
                bool distroExists = RouteCatalogue.QualifiedWslDistro(survey.WslDistros) is not null;
                return distroExists || existingUsable || HasStepSucceeded(route.Id, stepId, facts, sessionId);
            }
            if (stepId is "of.repo" or "of.install")
            {
                bool handInstalledDistro =
                    !survey.WslDistros.Any(d => string.Equals(d.Name, RouteCatalogue.WslDistroName, StringComparison.OrdinalIgnoreCase)) &&
                    RouteCatalogue.QualifiedWslDistro(survey.WslDistros) is not null;
                return handInstalledDistro || existingUsable || HasStepSucceeded(route.Id, stepId, facts, sessionId);
            }
        }

        if (route.Id == RouteCatalogue.WinSu2Id && stepId is "su2.download" or "su2.place")
            return existingUsable || HasStepSucceeded(route.Id, stepId, facts, sessionId);

        if (stepId is "of.identify")
        {
            var (identify, _) = LatestChecks(route.Id, facts);
            return identify is { Passed: true };
        }

        if (stepId is "smoke.openfoam" or "smoke.su2")
            return IsReady(route, facts, now);

        return HasStepSucceeded(route.Id, stepId, facts, sessionId);
    }

    private static bool CanOfferUndo(RouteDefinition route, string undoStepId, IReadOnlyList<SetupFactEnvelope> facts)
    {
        return undoStepId switch
        {
            "wsl.unregister" => HasAnySucceededStep(route.Id, "wsl.base.import", facts),
            "su2.remove" => HasAnySucceededStep(route.Id, "su2.place", facts),
            "cache.clear" => HasAnySucceededStep(route.Id, "wsl.base.download", facts) ||
                             HasAnySucceededStep(route.Id, "su2.download", facts),
            _ => false
        };
    }

    private static ExistingInstallInfo? FindSupportedExistingInstall(RouteDefinition route, HostSurveyFact? survey)
    {
        if (survey is null) return null;
        return survey.ExistingInstalls.FirstOrDefault(i =>
            i.IsSupportedVersion &&
            string.Equals(i.Backend, route.BackendName, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(i.Version, route.BackendVersion, StringComparison.OrdinalIgnoreCase));
    }

    private static bool HasMatchingAcceptance(string routeId, string installIdentitySha256, IReadOnlyList<SetupFactEnvelope> facts) =>
        facts.Any(f => f.Kind == SetupFactEnvelope.KindAcceptance &&
                       f.Acceptance is { } acc &&
                       string.Equals(acc.RouteId, routeId, StringComparison.Ordinal) &&
                       string.Equals(acc.InstallIdentitySha256, installIdentitySha256, StringComparison.Ordinal));

    /// <summary>
    /// The undo step whose success voids a step's earlier facts (Ruling 340): once setup removed the distro it made, that distro's
    /// import, package steps and checks no longer count; once it cleared its cache, the download no longer counts. Null: never voided.
    /// </summary>
    public static string? VoidingUndoStep(string routeId, string stepOrCheckId) => (routeId, stepOrCheckId) switch
    {
        (RouteCatalogue.WinWslOpenFoamId, "wsl.base.import" or "of.repo" or "of.install" or "of.identify" or "smoke.openfoam") => "wsl.unregister",
        (RouteCatalogue.WinWslOpenFoamId, "wsl.base.download") => "cache.clear",
        (RouteCatalogue.WinSu2Id, "su2.place" or "smoke.su2") => "su2.remove",
        (RouteCatalogue.WinSu2Id, "su2.download") => "cache.clear",
        _ => null
    };

    /// <summary>The index of the latest successful <paramref name="undoStepId"/> fact of the route, or -1.</summary>
    private static int LastUndoIndex(string routeId, string? undoStepId, IReadOnlyList<SetupFactEnvelope> facts)
    {
        if (undoStepId is null) return -1;
        for (int i = facts.Count - 1; i >= 0; i--)
        {
            if (facts[i].Kind == SetupFactEnvelope.KindStep && facts[i].Step is { Outcome: StepOutcome.Succeeded } s &&
                string.Equals(s.RouteId, routeId, StringComparison.Ordinal) && string.Equals(s.StepId, undoStepId, StringComparison.Ordinal))
                return i;
        }
        return -1;
    }

    /// <summary>
    /// Whether a survey after fact <paramref name="index"/> looked for the Linux and did not find it as WSL 2: removed by hand, turned into
    /// WSL 1, or WSL turned off. What was done or tested in it before that no longer counts, also when one of the same name is made
    /// anew. A survey that got no answer says nothing. A Linux of the same name under another registration id is another Linux, and one
    /// whose id cannot be read may be.
    /// </summary>
    /// <param name="registration">WSL's id of the Linux the fact is about.</param>
    /// <param name="byName">True for a step recorded without that id: then the name alone is compared.</param>
    private static bool LinuxGoneAfter(IReadOnlyList<SetupFactEnvelope> facts, int index, string linux, string? registration, bool byName = false)
    {
        for (int i = index + 1; i < facts.Count; i++)
            if (facts[i] is { Kind: SetupFactEnvelope.KindSurvey, Survey: { Os: SetupOs.Windows, WslAvailable: not null } seen } &&
                !seen.WslDistros.Any(d => d.Version >= 2 && string.Equals(d.Name, linux, StringComparison.OrdinalIgnoreCase) &&
                                          (byName || OneRegistration(registration, d.Registration))))
                return true;
        return false;
    }

    /// <summary>
    /// The newest thing known about WSL is a look that got no answer or an error: whether the solver works is not confirmed, so it is not
    /// Ready. The tests stay valid; the next look that is answered confirms them.
    /// </summary>
    private static bool LatestLookCouldNotConfirm(IReadOnlyList<SetupFactEnvelope> facts)
    {
        for (int i = facts.Count - 1; i >= 0; i--)
        {
            if (facts[i] is { Kind: SetupFactEnvelope.KindSurvey, Survey: { } look }) return look is { Os: SetupOs.Windows, WslAvailable: null };
            if (facts[i] is { Kind: SetupFactEnvelope.KindCheck, Check: { Kind: BackendCheckKind.Smoke, Passed: true } }) return false;
        }
        return false;
    }

    private const string LinuxRoot = "wsl://";

    /// <summary>The newest start and test of the solver that still count: not voided by a removal, and the very Linux they ran in still there.</summary>
    public static (BackendCheckFact? Identify, BackendCheckFact? Smoke) LatestChecks(string routeId, IReadOnlyList<SetupFactEnvelope> facts)
    {
        BackendCheckFact? identify = null, smoke = null;
        string smokeStep = routeId == RouteCatalogue.WinSu2Id ? "smoke.su2" : "smoke.openfoam";
        int voidedThrough = LastUndoIndex(routeId, VoidingUndoStep(routeId, smokeStep), facts);
        for (int i = voidedThrough + 1; i < facts.Count; i++)
        {
            var f = facts[i];
            if (f.Kind != SetupFactEnvelope.KindCheck || f.Check is not { } c) continue;
            if (!string.Equals(c.RouteId, routeId, StringComparison.Ordinal)) continue;
            if (c.InstallRoot.StartsWith(LinuxRoot, StringComparison.Ordinal) && LinuxGoneAfter(facts, i, c.InstallRoot[LinuxRoot.Length..], c.Registration)) continue;
            if (c.Kind == BackendCheckKind.Identify) identify = c;
            else if (c.Kind == BackendCheckKind.Smoke) smoke = c;
        }
        return (identify, smoke);
    }

    private static HostSurveyFact? LatestSurvey(IReadOnlyList<SetupFactEnvelope> facts)
    {
        for (int i = facts.Count - 1; i >= 0; i--)
            if (facts[i].Kind == SetupFactEnvelope.KindSurvey && facts[i].Survey is not null)
                return facts[i].Survey;
        return null;
    }

    private static EnvironmentStepFact? LatestStepSinceSurvey(string routeId, IReadOnlyList<SetupFactEnvelope> facts, string? sessionId)
    {
        for (int i = facts.Count - 1; i >= 0; i--)
        {
            if (facts[i].Kind == SetupFactEnvelope.KindSurvey) return null;
            if (facts[i].Kind == SetupFactEnvelope.KindStep && facts[i].Step is { } s &&
                string.Equals(s.RouteId, routeId, StringComparison.Ordinal) &&
                (sessionId is null || string.Equals(s.SessionId, sessionId, StringComparison.Ordinal)))
                return s;
        }
        return null;
    }

    /// <summary>Done by this session: succeeded, or skipped because the step found its own result already in place (Ruling 340).</summary>
    private static bool HasStepSucceeded(string routeId, string stepId, IReadOnlyList<SetupFactEnvelope> facts, string? sessionId)
    {
        string? undo = VoidingUndoStep(routeId, stepId);
        for (int i = LastUndoIndex(routeId, undo, facts) + 1; i < facts.Count; i++)
        {
            if (facts[i] is { Kind: SetupFactEnvelope.KindStep, Step: { Outcome: StepOutcome.Succeeded or StepOutcome.Skipped } s } &&
                string.Equals(s.RouteId, routeId, StringComparison.Ordinal) &&
                string.Equals(s.StepId, stepId, StringComparison.Ordinal) &&
                (sessionId is null || string.Equals(s.SessionId, sessionId, StringComparison.Ordinal)) &&
                !(undo == "wsl.unregister" && s.Target is { } linux && LinuxGoneAfter(facts, i, linux, s.Registration, byName: s.Registration is null)))
                return true;
        }
        return false;
    }

    /// <summary>Setup itself made it (a skip made nothing), and no later undo removed it: what an undo step may offer to remove.</summary>
    private static bool HasAnySucceededStep(string routeId, string stepId, IReadOnlyList<SetupFactEnvelope> facts) =>
        facts.Skip(LastUndoIndex(routeId, VoidingUndoStep(routeId, stepId), facts) + 1).Any(f =>
            f.Kind == SetupFactEnvelope.KindStep &&
            f.Step is { Outcome: StepOutcome.Succeeded } s &&
            string.Equals(s.RouteId, routeId, StringComparison.Ordinal) &&
            string.Equals(s.StepId, stepId, StringComparison.Ordinal));
}
