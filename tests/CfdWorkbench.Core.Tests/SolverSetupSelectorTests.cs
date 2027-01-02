using CfdWorkbench.Core;
using CfdWorkbench.Core.SolverSetup;
using static CfdWorkbench.Core.Tests.IdentityTests;

namespace CfdWorkbench.Core.Tests;

/// <summary>
/// Pure zero-I/O tests for Guided Solver Setup core (W8-SLV-CORE, T1):
/// Route catalogue manifest hash (A8.5), StepSelector (R1-R5, SETUP-05, SETUP-07, SETUP-08),
/// SolverLauncherPolicy (M1, M2, M3, M6), SetupCopyLint (SETUP-04), and SetupReportBuilder (zero PII).
/// </summary>
internal static class SolverSetupSelectorTests
{
    internal static void Run()
    {
        Check("SolverSetup_RouteCatalogue_PinsAndManifestHashVerify", RouteCataloguePinsAndManifest);
        Check("SolverSetup_Selector_RecommendationsAndNoRouteHonest", SelectorRecommendations);
        Check("SolverSetup_Selector_OneStepInvariantAndAllowedNextProgression", OneStepInvariantAndProgression);
        Check("SolverSetup_Selector_ResumeRederivationClosesInterruptedAndChecksDone", ResumeRederivation);
        Check("SolverSetup_Selector_ExistingInstallVerifiedAndUnverifiedType2", ExistingInstallDrSec1A);
        Check("SolverSetup_Selector_ReadyOnlyFromPassingIdentifyAndSmokeWithDisallowing", ReadyDerivation);
        Check("SolverSetup_Selector_FailureHoldsUntilANewerSurvey_ThenItsStepCanStart", FailureUntilANewerSurvey);
        Check("SolverSetup_WslReadiness_NoClockChangeMovesTheRestartNote", ClockNeverMovesTheNote);
        Check("SolverSetup_WslReadiness_OldAnsweredNote_DoesNotHideALaterPendingRestart", LaterPendingRestart);
        Check("SolverSetup_Selector_ReadyEndsWhenANewerSurveyListsNoLinux_NotWhenItIsSilent", ReadyNeedsItsLinux);
        Check("SolverSetup_WslReadiness_AChangedBootNumberAlone_NeverPassesAPendingRestart", BootNumberAloneProvesNothing);
        Check("SolverSetup_Selector_AnUnconfirmedLook_IsNeverReady_AndVoidsNothing", UnconfirmedIsNotReady);
        Check("SolverSetup_Selector_Ready_EveryReader_OneRegistration_TheOneThereNow", OneRegistrationTable);
        Check("SolverSetup_Policy_ControlDictBannerArgvAndCleanEnv", LauncherPolicyRules);
        Check("SolverSetup_CopyLint_RejectsCommandsAndAllowsProse", CopyLintRules);
        Check("SolverSetup_ReportBuilder_StripsPiiAndCredentials", ReportBuilderZeroPii);
        Check("SolverSetup_StepCard_DownloadSizeFromTheProcessorsPin_Arm64Shows62MB", DownloadSizeFromPin);
        Check("SolverSetup_Selector_SkippedIsDone_RemovalVoidsTheDistrosStepsAndChecks", SkippedAndRemovalVoiding);
    }

    private static void RouteCataloguePinsAndManifest()
    {
        RouteCatalogue.VerifyManifest();
        Equal(2, RouteCatalogue.AllRoutes.Count);

        // Ruling 310 D1: Windows is the only target, so every route, OS value and cause is Windows-only.
        Equal("Windows,Other", string.Join(",", Enum.GetNames(typeof(SetupOs))));
        Equal(true, RouteCatalogue.AllRoutes.All(r => r.Os == SetupOs.Windows));
        // Ruling 339 (OQ-3): one neutral name the setup imports, then the hand-installed -arm64 distro; literal here on purpose,
        // so a rename of the constants is seen.
        Equal("cfdw-openfoam2512", RouteCatalogue.WslDistroName);
        Equal("cfdw-openfoam2512,cfdw-openfoam2512-arm64", string.Join(",", RouteCatalogue.WslDistroCandidates));

        var winWsl = RouteCatalogue.GetRoute(RouteCatalogue.WinWslOpenFoamId);
        Equal(SetupOs.Windows, winWsl.Os);
        Equal("bb415d824822c4b878125729af451a5d18fb13d1cf5cbed9a7393ad64ac6039e",
            winWsl.Pins.Single(p => p.Id == "ubuntu-wsl-amd64").Sha256);
        Equal("c59e65ffd99c9143fd7c2594dc9776e9d7190124965efdb667e28677d93f3fed",
            winWsl.Pins.Single(p => p.Id == "openfoam2512-deb").Sha256);
        Equal(9, winWsl.Steps.Count);

        var winSu2 = RouteCatalogue.GetRoute(RouteCatalogue.WinSu2Id);
        Equal("4466fe21aedb5e0bad57afd45f829acbdec6ec79fe8c3f8954ddea06a4b4bc11",
            winSu2.Pins.Single(p => p.Id == "su2-win64-omp").Sha256);
        Equal(4, winSu2.Steps.Count);

        // Every cause code in the catalogue maps to a non-empty plain-words summary and one next step (R3).
        // 27 causes on main 9f2dfbbe, less the five causes that left with the removed second-platform route (Ruling 310 D1), plus
        // wsl.name-taken: the executor's refusal when the target name is already taken by a distro setup did not make (Ruling 340);
        // and its two neighbours, a Linux that setup cannot prove to be its own and a mark that cannot be read (Ruling 441 D4).
        Equal(32, RouteCatalogue.AllCauses.Count);
        Equal("wsl.name-taken", RouteCatalogue.GetCause("wsl.name-taken").Code);
        Equal(false, RouteCatalogue.AllCauses.Any(c => c.Code.StartsWith("mac.", StringComparison.Ordinal)));
        foreach (var cause in RouteCatalogue.AllCauses)
        {
            Equal(true, !string.IsNullOrWhiteSpace(cause.Summary));
            Equal(true, !string.IsNullOrWhiteSpace(cause.NextStep));
        }

        // Tampered manifest must fail closed with SETUP-MANIFEST-HASH (A8.5).
        var tampered = new List<RouteDefinition>(RouteCatalogue.AllRoutes);
        tampered[0] = tampered[0] with { ExpectedBuildId = "_tampered" };
        Refuses("SETUP-MANIFEST-HASH", () => RouteCatalogue.VerifyManifest(tampered));
    }

    private static void SelectorRecommendations()
    {
        var win11 = MakeSurvey(SetupOs.Windows, 26100, SetupArch.X64);
        var (winRoute, winBlocker) = StepSelector.RecommendRoute(win11);
        Equal(RouteCatalogue.WinWslOpenFoamId, winRoute?.Id);
        Equal((string?)null, winBlocker);
        Equal(2, StepSelector.AvailableRoutes(win11).Count);

        var winArm = MakeSurvey(SetupOs.Windows, 28000, SetupArch.Arm64);
        var (winArmRoute, winArmBlocker) = StepSelector.RecommendRoute(winArm);
        Equal(RouteCatalogue.WinWslOpenFoamId, winArmRoute?.Id);
        Equal((string?)null, winArmBlocker);

        var oldWin = MakeSurvey(SetupOs.Windows, 18363, SetupArch.X64);
        var (oldWinRoute, oldWinBlocker) = StepSelector.RecommendRoute(oldWin);
        Equal((RouteDefinition?)null, oldWinRoute);
        Equal("win.build-too-old", oldWinBlocker);

        // Any non-Windows host has no route (Ruling 310 D1).
        var other = MakeSurvey(SetupOs.Other, 15, SetupArch.Arm64);
        var (otherRoute, otherBlocker) = StepSelector.RecommendRoute(other);
        Equal((RouteDefinition?)null, otherRoute);
        Equal("unknown", otherBlocker);
    }

    private static void OneStepInvariantAndProgression()
    {
        var route = RouteCatalogue.GetRoute(RouteCatalogue.WinWslOpenFoamId);
        var survey = MakeSurvey(SetupOs.Windows, 26100, SetupArch.X64, wslAvailable: false, rebootPending: false);
        var t0 = DateTimeOffset.Parse("2026-11-23T12:00:00Z");

        var facts = new List<SetupFactEnvelope> { SetupFactEnvelope.ForSurvey(survey) };
        var allowed0 = StepSelector.AllowedNext(route, survey, facts, Now, "s1");
        Equal("wsl.enable", StepSelector.RailsNext(route, survey, facts, Now, "s1"));
        Equal(true, allowed0.Contains("wsl.enable"));
        Equal(false, allowed0.Contains("smoke.openfoam"));
        Equal(false, allowed0.Contains("wsl.unregister"));

        // Open attempt enforces one-step-at-a-time invariant: AllowedNext is empty while a step is Started.
        facts.Add(SetupFactEnvelope.ForStep(new EnvironmentStepFact(
            "f1", "s1", route.Id, route.Version, "wsl.enable", "c1",
            t0, null, StepOutcome.Started, null, null, true, 0, null, null)));
        var allowedDuring = StepSelector.AllowedNext(route, survey, facts, Now, "s1");
        Equal(0, allowedDuring.Count);
        Equal((string?)null, StepSelector.RailsNext(route, survey, facts, Now, "s1"));

        // Completing wsl.enable with NeedsRestart moves rails to os.restart.
        facts.Add(SetupFactEnvelope.ForStep(new EnvironmentStepFact(
            "f2", "s1", route.Id, route.Version, "wsl.enable", "c1",
            t0, t0.AddSeconds(10), StepOutcome.NeedsRestart, null, 0, true, 0, null, 10_000)));
        var surveyRestart = survey with { RebootPending = true, WslAvailable = false };
        facts.Add(SetupFactEnvelope.ForSurvey(surveyRestart));
        Equal("os.restart", StepSelector.RailsNext(route, surveyRestart, facts, Now, "s1"));
    }

    private static void ResumeRederivation()
    {
        var route = RouteCatalogue.GetRoute(RouteCatalogue.WinWslOpenFoamId);
        var t0 = DateTimeOffset.Parse("2026-11-23T12:00:00Z");
        var preRestartSurvey = MakeSurvey(SetupOs.Windows, 26100, SetupArch.X64, wslAvailable: false, rebootPending: true);

        // Simulate crash/restart with an open Started attempt for os.restart.
        var facts = new List<SetupFactEnvelope>
        {
            SetupFactEnvelope.ForSurvey(preRestartSurvey),
            SetupFactEnvelope.ForStep(new EnvironmentStepFact(
                "f1", "s1", route.Id, route.Version, "wsl.enable", "c1",
                t0, t0.AddSeconds(8), StepOutcome.NeedsRestart, null, 0, true, 0, null, 8000)),
            SetupFactEnvelope.ForStep(new EnvironmentStepFact(
                "f2", "s1", route.Id, route.Version, "os.restart", "c2",
                t0.AddSeconds(10), null, StepOutcome.Started, null, null, false, 0, null, null))
        };

        // On relaunch: CloseInterrupted closes open attempt as Interrupted.
        var closed = StepSelector.CloseInterrupted(facts, t0.AddMinutes(2));
        Equal(1, closed.Count);
        Equal(StepOutcome.Interrupted, closed[0].Step!.Outcome);
        Equal("os.restart", closed[0].Step!.StepId);

        facts.AddRange(closed);
        // Fresh survey after restart sees WSL 2 ready and no reboot pending -> done-checks pass for wsl.enable & os.restart!
        var postRestartSurvey = MakeSurvey(SetupOs.Windows, 26100, SetupArch.X64, wslAvailable: true, wslVersion: 2, rebootPending: false);
        facts.Add(SetupFactEnvelope.ForSurvey(postRestartSurvey));

        var state = StepSelector.DeriveSessionState(route, postRestartSurvey, facts, Now, "s1");
        Equal(true, state.ResumedFromInterruption);
        Equal(false, state.HasOpenAttempt);
        Equal("wsl.base.download", state.RailsNext);
    }

    /// <summary>
    /// A failure is the answer until the computer is looked at again; then the step it stopped at is offered with its own buttons (SETUP r1,
    /// slice 2). Before, the failure stayed for the whole session, whatever the person repaired.
    /// </summary>
    private static void FailureUntilANewerSurvey()
    {
        var route = RouteCatalogue.GetRoute(RouteCatalogue.WinWslOpenFoamId);
        var survey = MakeSurvey(SetupOs.Windows, 26100, SetupArch.X64);
        var t0 = DateTimeOffset.Parse("2026-11-23T12:00:00Z");
        foreach (var (outcome, cause) in new[]
                 {
                     (StepOutcome.Failed, "net.offline"), (StepOutcome.Refused, "disk.low"), (StepOutcome.Declined, "win.uac-declined"), (StepOutcome.Failed, "unknown")
                 })
        {
            var facts = new List<SetupFactEnvelope>
            {
                SetupFactEnvelope.ForSurvey(survey),
                SetupFactEnvelope.ForStep(new EnvironmentStepFact("f1", "s1", route.Id, route.Version, "wsl.base.download", null, t0, t0.AddSeconds(3),
                    outcome, cause, 1, false, 0, null, 3000))
            };
            var failed = StepSelector.DeriveSessionState(route, survey, facts, Now, "s1");
            Equal(cause == "unknown" ? SetupScreenKind.FailedUnknown : SetupScreenKind.FailedKnown, failed.Screen, "the failure is shown: " + cause);
            Equal(SolverReadiness.NotReady, StepSelector.DeriveSolverStatus(route, survey, facts, Now, "s1").Readiness);

            facts.Add(SetupFactEnvelope.ForSurvey(survey));
            var after = StepSelector.DeriveSessionState(route, survey, facts, Now, "s1");
            Equal(SetupScreenKind.StepReady, after.Screen, "a newer survey offers the step: " + cause);
            Equal("wsl.base.download", after.ActiveStepId);
            Equal(true, after.AllowedNext.Contains("wsl.base.download"));
        }
    }

    /// <summary>Setup's restart note, written in boot 7.</summary>
    private static SetupFactEnvelope RestartNote(DateTimeOffset at) => SetupFactEnvelope.ForStep(new EnvironmentStepFact(
        "note", "s1", RouteCatalogue.WinWslOpenFoamId, "2512.1.0", "wsl.enable", null, at, at, StepOutcome.NeedsRestart, null, 0, true, 0, null, 5, BootId: 7));

    private static void ClockNeverMovesTheNote()
    {
        var t0 = DateTimeOffset.Parse("2026-12-31T12:00:00Z");
        var survey = MakeSurvey(SetupOs.Windows, 26100, SetupArch.X64);
        List<SetupFactEnvelope> facts = [RestartNote(t0)];
        // The clock is set two hours forward in the same boot: no restart happened. Fast startup keeps the number too.
        var forward = survey with { AtUtc = t0.AddHours(2).AddMinutes(1), BootId = 7 };
        Equal(WslState.RestartNeeded, WslReadiness.Judge(RouteCatalogue.WinWslOpenFoamId, forward, facts), "a clock set forward is no restart");
        // Windows did restart, and the clock was set a day back.
        var back = survey with { AtUtc = t0.AddDays(-1), BootId = 8 };
        Equal(WslState.Ready, WslReadiness.Judge(RouteCatalogue.WinWslOpenFoamId, back, facts), "a clock set back hides no restart");
        // Notes of an older app carry no number: Windows' signs decide, as they did then.
        List<SetupFactEnvelope> old = [SetupFactEnvelope.ForStep(RestartNote(t0).Step! with { BootId = null })];
        Equal(WslState.Ready, WslReadiness.Judge(RouteCatalogue.WinWslOpenFoamId, back, old));
        Equal(WslState.RestartNeeded, WslReadiness.Judge(RouteCatalogue.WinWslOpenFoamId, back with { RebootPending = true }, old));
    }

    /// <summary>If a shutdown with fast startup should change the number, Windows' own sign is still set and no restart happened.</summary>
    private static void BootNumberAloneProvesNothing()
    {
        var t0 = DateTimeOffset.Parse("2026-12-31T12:00:00Z");
        var after = MakeSurvey(SetupOs.Windows, 26100, SetupArch.X64) with { BootId = 8, RebootPending = true };
        Equal(WslState.RestartNeeded, WslReadiness.Judge(RouteCatalogue.WinWslOpenFoamId, after, [RestartNote(t0), SetupFactEnvelope.ForSurvey(after)]));
        Equal(WslState.RestartNeeded, WslReadiness.Judge(RouteCatalogue.WinWslOpenFoamId, after with { RebootPending = null }, [RestartNote(t0)]), "a sign that could not be read is no all-clear");
        Equal(WslState.Ready, WslReadiness.Judge(RouteCatalogue.WinWslOpenFoamId, after with { RebootPending = false }, [RestartNote(t0)]), "another boot, and Windows waits for nothing");
    }

    private static void UnconfirmedIsNotReady()
    {
        var route = RouteCatalogue.GetRoute(RouteCatalogue.WinWslOpenFoamId);
        var t0 = DateTimeOffset.Parse("2026-12-31T12:00:00Z");
        const string Linux = "cfdw-openfoam2512", Id = "{11111111-1111-1111-1111-111111111111}";
        var good = MakeSurvey(SetupOs.Windows, 26100, SetupArch.Arm64) with { WslDistros = [new WslDistroInfo(Linux, "Stopped", 2, true, Id)] };
        SetupFactEnvelope Chk(BackendCheckKind kind) => SetupFactEnvelope.ForCheck(new BackendCheckFact(
            "c" + kind, t0, route.Id, "OpenFOAM", "v2512", "wsl://" + Linux, "id", true, kind, true, route.ExpectedBuildId, "Disallowing",
            kind == BackendCheckKind.Smoke ? "courant_mean" : null, kind == BackendCheckKind.Smoke ? 0.222158 : null, 1e-3, true, 100, null, Id));
        List<SetupFactEnvelope> facts = [SetupFactEnvelope.ForSurvey(good), Chk(BackendCheckKind.Identify), Chk(BackendCheckKind.Smoke)];
        Equal(true, StepSelector.IsReady(route, facts, Now), "positive control");
        // WSL fails or is silent, and its list still names the Linux: nobody confirmed that it works.
        var unsure = good with { WslAvailable = null };
        facts.Add(SetupFactEnvelope.ForSurvey(unsure));
        Equal(false, StepSelector.IsReady(route, facts, Now), "a look that could not confirm is never Ready");
        var state = StepSelector.DeriveSessionState(route, unsure, facts, Now, "s1");
        Equal("wsl.no-answer", state.CauseCode);
        Equal(false, StepSelector.DeriveSolverStatus(route, unsure, facts, Now, "s1").Readiness == SolverReadiness.Ready);
        facts.Add(SetupFactEnvelope.ForSurvey(good));
        Equal(true, StepSelector.IsReady(route, facts, Now), "the next look confirms it, and nothing has to be tested again");
    }

    private static void LaterPendingRestart()
    {
        var t0 = DateTimeOffset.Parse("2026-12-31T12:00:00Z");
        string id = RouteCatalogue.WinWslOpenFoamId;
        // Windows had run for an hour in the boot of the note, and has run for a minute now: that is a restart.
        var noted = MakeSurvey(SetupOs.Windows, 26100, SetupArch.X64) with { BootId = 7, RebootPending = true, UptimeMs = 3_600_000 };
        var after = noted with { BootId = 8, RebootPending = false, UptimeMs = 60_000 };
        var pending = after with { RebootPending = true };
        List<SetupFactEnvelope> facts = [SetupFactEnvelope.ForSurvey(noted), RestartNote(t0), SetupFactEnvelope.ForSurvey(pending)];
        Equal(WslState.RestartNeeded, WslReadiness.Judge(id, pending with { UptimeMs = 3_700_000 }, facts[..2]), "Windows ran on, as fast startup lets it: no restart, whatever the number says");
        Equal(WslState.Ready, WslReadiness.Judge(id, pending, facts), "the sign that never went away has had its one restart");
        facts.Add(SetupFactEnvelope.ForSurvey(after));
        Equal(WslState.Ready, WslReadiness.Judge(id, after, facts));
        facts.Add(SetupFactEnvelope.ForSurvey(pending));
        Equal(WslState.RestartNeeded, WslReadiness.Judge(id, pending, facts), "a sign that went away and came back is a new one");
        Equal(WslState.Ready, WslReadiness.Judge(id, pending with { WslDistros = [new WslDistroInfo("Ubuntu", "Stopped", 2, true)] }, facts), "a WSL 2 Linux is there, so WSL works");
    }

    private static void ReadyNeedsItsLinux()
    {
        var route = RouteCatalogue.GetRoute(RouteCatalogue.WinWslOpenFoamId);
        var t0 = DateTimeOffset.Parse("2026-12-31T12:00:00Z");
        const string Linux = "cfdw-openfoam2512", Id = "{11111111-1111-1111-1111-111111111111}";
        var with2 = MakeSurvey(SetupOs.Windows, 26100, SetupArch.Arm64) with { WslDistros = [new WslDistroInfo(Linux, "Stopped", 2, true, Id)] };
        SetupFactEnvelope Step(string id) => SetupFactEnvelope.ForStep(new EnvironmentStepFact(
            "f-" + id, "s1", route.Id, route.Version, id, null, t0, t0, StepOutcome.Succeeded, null, 0, false, 0, null, 10, Linux, "line"));
        SetupFactEnvelope Chk(BackendCheckKind kind) => SetupFactEnvelope.ForCheck(new BackendCheckFact(
            "c" + kind, t0, route.Id, "OpenFOAM", "v2512", "wsl://" + Linux, "id", true, kind, true, route.ExpectedBuildId, "Disallowing",
            kind == BackendCheckKind.Smoke ? "courant_mean" : null, kind == BackendCheckKind.Smoke ? 0.222158 : null, 1e-3, true, 100, null, Id));
        List<SetupFactEnvelope> ready =
            [SetupFactEnvelope.ForSurvey(with2), Step("wsl.base.import"), Step("of.repo"), Step("of.install"), Chk(BackendCheckKind.Identify), Chk(BackendCheckKind.Smoke)];
        SetupSessionState After(HostSurveyFact survey) => StepSelector.DeriveSessionState(route, survey, [.. ready, SetupFactEnvelope.ForSurvey(survey)], Now, "s1");

        Equal(SetupScreenKind.Ready, After(with2).Screen, "positive control: the Linux is there");
        Equal("wsl.no-answer", After(with2 with { WslAvailable = null, WslDistros = [] }).CauseCode, "a silent WSL confirms nothing, and says so");
        foreach (var (what, survey) in new[]
                 {
                     ("removed", with2 with { WslDistros = [] }), ("another Linux only", with2 with { WslDistros = [new WslDistroInfo("Ubuntu", "Stopped", 2, true)] }),
                     ("turned into WSL 1", with2 with { WslDistros = [new WslDistroInfo(Linux, "Stopped", 1, true)] })
                 })
        {
            var gone = After(survey);
            Equal(false, gone.Ready, what);
            Equal("wsl.base.download", gone.RailsNext, what + ": the way back is offered");
        }
        // Another Linux of the same name, between two looks: only WSL's id tells them apart. One that cannot be read confirms nothing.
        foreach (string? id in new[] { "{22222222-2222-2222-2222-222222222222}", null })
            Equal(false, After(with2 with { WslDistros = [new WslDistroInfo(Linux, "Stopped", 2, true, id)] }).Ready, "the tests ran in another registration than " + (id ?? "(not read)"));
        // The Linux made anew is a new one: the old one's test does not count for it.
        List<SetupFactEnvelope> anew = [.. ready, SetupFactEnvelope.ForSurvey(with2 with { WslDistros = [] }), Step("wsl.base.import"), SetupFactEnvelope.ForSurvey(with2)];
        Equal(false, StepSelector.IsReady(route, anew, Now), "a Linux made anew has not been tested");
    }

    /// <summary>Every reader of the stored checks asks one rule: both ran in one and the same registration, the one that is there now.</summary>
    private static void OneRegistrationTable()
    {
        var route = RouteCatalogue.GetRoute(RouteCatalogue.WinWslOpenFoamId);
        var t0 = DateTimeOffset.Parse("2026-12-31T12:00:00Z");
        const string Linux = "cfdw-openfoam2512", A = "{11111111-1111-1111-1111-111111111111}", B = "{22222222-2222-2222-2222-222222222222}";
        HostSurveyFact Lists(string? id) => MakeSurvey(SetupOs.Windows, 26100, SetupArch.Arm64) with { WslDistros = [new WslDistroInfo(Linux, "Stopped", 2, true, id)] };
        SetupFactEnvelope Chk(BackendCheckKind kind, string? id) => SetupFactEnvelope.ForCheck(new BackendCheckFact(
            "c" + kind, t0, route.Id, "OpenFOAM", "v2512", "wsl://" + Linux, "id", true, kind, true, route.ExpectedBuildId, "Disallowing",
            kind == BackendCheckKind.Smoke ? "courant_mean" : null, kind == BackendCheckKind.Smoke ? 0.222158 : null, 1e-3, true, 100, null, id));
        var wrong = new List<string>();
        var damaged = Chk(BackendCheckKind.Smoke, A);
        damaged = damaged with { Check = damaged.Check! with { InstallRoot = @"D:\elsewhere" } };
        if (StepSelector.IsReady(route, [Chk(BackendCheckKind.Identify, A), damaged], Now)) wrong.Add("a test that names no Linux: Ready");
        // Nothing was looked at since the checks: only the read at this moment can tell.
        foreach (var (what, there) in new (string, RegistrationNow)[]
                     { ("another one since", new(true, B)), ("gone since", new(true, null)), ("unreadable since", new(false, null)) })
        {
            List<SetupFactEnvelope> facts = [SetupFactEnvelope.ForSurvey(Lists(A)), Chk(BackendCheckKind.Identify, A), Chk(BackendCheckKind.Smoke, A)];
            if (StepSelector.IsReady(route, facts, _ => there)) wrong.Add(what + ": Ready");
            var judged = StepSelector.JudgeStoredTest(facts, _ => there);
            var expected = !there.CanTell ? StoredTest.CannotTell : there.Id is null ? StoredTest.LinuxGone : StoredTest.HasToRunAgain;
            if (judged != expected) wrong.Add(what + ": " + judged);
        }
        foreach (var (what, started, tested, later, ready) in new (string, string?, string?, HostSurveyFact?, bool)[]
                 {
                     ("same id", A, A, null, true),
                     ("same id, listed now", A, A, Lists(A), true),
                     ("tested in another", A, B, null, false),
                     ("another one is there now", A, A, Lists(B), false),
                     ("no id in either record", null, null, null, false),
                     ("no id in the test's record", A, null, null, false),
                     ("no id in the start's record", null, A, null, false),
                     ("no id, and a later look", null, null, Lists(A), false),
                     ("id unreadable now", A, A, Lists(null), false),
                 })
        {
            List<SetupFactEnvelope> facts = [SetupFactEnvelope.ForSurvey(Lists(started ?? A)), Chk(BackendCheckKind.Identify, started), Chk(BackendCheckKind.Smoke, tested)];
            if (later is not null) facts.Add(SetupFactEnvelope.ForSurvey(later));
            var survey = later ?? Lists(started ?? A);
            var session = StepSelector.DeriveSessionState(route, survey, facts, Now, "s1");
            foreach (var (reader, said) in new[]
                     {
                         ("IsReady", StepSelector.IsReady(route, facts, Now)),
                         ("session", session.Ready),
                         ("screen", session.Screen == SetupScreenKind.Ready),
                         ("status", StepSelector.DeriveSolverStatus(route, survey, facts, Now, "s1").Readiness == SolverReadiness.Ready),
                         ("status without a route", StepSelector.DeriveSolverStatus(null, null, facts, Now).Readiness == SolverReadiness.Ready),
                     })
                if (said != ready) wrong.Add($"{what}: {reader} says Ready={said}");
        }
        Equal("", string.Join("; ", wrong));
    }

    /// <summary>The Linux there now is the one the stored checks of these cases ran in.</summary>
    private static RegistrationNow Now(string linux) => new(true, "{11111111-1111-1111-1111-111111111111}");

    private static void ExistingInstallDrSec1A()
    {
        var route = RouteCatalogue.GetRoute(RouteCatalogue.WinSu2Id);
        var t0 = DateTimeOffset.Parse("2026-11-23T12:00:00Z");
        const int build = 22631;

        // Case 1: Existing install matches pin -> skips download/place straight to the smoke step.
        var verifiedExisting = new ExistingInstallInfo("SU2", "v8.5.0", @"C:\su2", "hash-pin-ok", true, true);
        var surveyVerified = MakeSurvey(SetupOs.Windows, build, SetupArch.Arm64, existing: [verifiedExisting]);
        var factsVerified = new List<SetupFactEnvelope> { SetupFactEnvelope.ForSurvey(surveyVerified) };
        Equal("smoke.su2", StepSelector.RailsNext(route, surveyVerified, factsVerified, Now, "s1"));
        // Pre-existing install NEVER exposes the su2.remove undo step!
        Equal(false, StepSelector.AllowedNext(route, surveyVerified, factsVerified, Now, "s1").Contains("su2.remove"));

        // Case 2: Existing install does NOT match pin -> default rails offers the tested download;
        // once InstallAcceptanceFact matches identity H1, skips to the smoke step.
        var unverifiedH1 = new ExistingInstallInfo("SU2", "v8.5.0", @"C:\su2", "hash-unverified-h1", false, true);
        var surveyUnverified = MakeSurvey(SetupOs.Windows, build, SetupArch.Arm64, existing: [unverifiedH1]);
        var factsUnverified = new List<SetupFactEnvelope> { SetupFactEnvelope.ForSurvey(surveyUnverified) };
        var stateBeforeAccept = StepSelector.DeriveSessionState(route, surveyUnverified, factsUnverified, Now, "s1");
        Equal(SetupScreenKind.ExistingUnverified, stateBeforeAccept.Screen);
        Equal("su2.download", stateBeforeAccept.RailsNext);

        factsUnverified.Add(SetupFactEnvelope.ForAcceptance(
            new InstallAcceptanceFact("acc-1", t0, "hash-unverified-h1", route.Id, "COPY-UNVERIFIED")));
        Equal("smoke.su2", StepSelector.RailsNext(route, surveyUnverified, factsUnverified, Now, "s1"));

        // Type-2 by identity: if existing install identity changes to H2, old H1 acceptance is voided!
        var unverifiedH2 = unverifiedH1 with { InstallIdentitySha256 = "hash-unverified-h2" };
        var surveyChanged = MakeSurvey(SetupOs.Windows, build, SetupArch.Arm64, existing: [unverifiedH2]);
        factsUnverified.Add(SetupFactEnvelope.ForSurvey(surveyChanged));
        var stateAfterChange = StepSelector.DeriveSessionState(route, surveyChanged, factsUnverified, Now, "s1");
        Equal(SetupScreenKind.ExistingUnverified, stateAfterChange.Screen);
        Equal("su2.download", stateAfterChange.RailsNext);

        // Setup-placed install DOES expose the su2.remove undo step.
        var placedFacts = new List<SetupFactEnvelope>
        {
            SetupFactEnvelope.ForSurvey(MakeSurvey(SetupOs.Windows, build, SetupArch.Arm64)),
            SetupFactEnvelope.ForStep(new EnvironmentStepFact("p1", "s2", route.Id, route.Version, "su2.place", "c3",
                t0, t0.AddSeconds(5), StepOutcome.Succeeded, null, 0, false, 0, null, 5000))
        };
        Equal(true, StepSelector.AllowedNext(route, MakeSurvey(SetupOs.Windows, build, SetupArch.Arm64), placedFacts, Now, "s2").Contains("su2.remove"));
    }

    private static void ReadyDerivation()
    {
        var route = RouteCatalogue.GetRoute(RouteCatalogue.WinWslOpenFoamId);
        var t0 = DateTimeOffset.Parse("2026-11-23T12:00:00Z");

        var identifyPass = new BackendCheckFact("bc-1", t0, route.Id, "OpenFOAM", "v2512", "wsl://" + RouteCatalogue.WslDistroName,
            "hash-ok", true, BackendCheckKind.Identify, true, "_bd2b6720-20260127", "Disallowing", null, null, null, true, 500, null, "{11111111-1111-1111-1111-111111111111}");

        // Identify alone -> NOT Ready.
        Equal(false, StepSelector.IsReady(route, [SetupFactEnvelope.ForCheck(identifyPass)], Now));

        // Smoke with Allowing banner -> NOT Ready (M2).
        var smokeAllowing = new BackendCheckFact("bc-2", t0.AddSeconds(5), route.Id, "OpenFOAM", "v2512", "wsl://" + RouteCatalogue.WslDistroName,
            "hash-ok", true, BackendCheckKind.Smoke, true, "_bd2b6720-20260127", "Allowing", "courant_mean", 0.222158, 1e-3, true, 4000, null, "{11111111-1111-1111-1111-111111111111}");
        Equal(false, StepSelector.IsReady(route, [SetupFactEnvelope.ForCheck(identifyPass), SetupFactEnvelope.ForCheck(smokeAllowing)], Now));

        // Smoke with scalar outside tolerance -> NOT Ready.
        var smokeBadScalar = smokeAllowing with { BannerStatus = "Disallowing", SmokeScalarValue = 0.250 };
        Equal(false, StepSelector.IsReady(route, [SetupFactEnvelope.ForCheck(identifyPass), SetupFactEnvelope.ForCheck(smokeBadScalar)], Now));

        // Smoke with missing output files -> NOT Ready.
        var smokeNoOutputs = smokeAllowing with { BannerStatus = "Disallowing", OutputFilesPresent = false };
        Equal(false, StepSelector.IsReady(route, [SetupFactEnvelope.ForCheck(identifyPass), SetupFactEnvelope.ForCheck(smokeNoOutputs)], Now));

        // Passing Identify + Smoke with Disallowing, outputs present, scalar in tolerance -> Ready!
        var smokePass = smokeAllowing with { BannerStatus = "Disallowing" };
        Equal(true, StepSelector.IsReady(route, [SetupFactEnvelope.ForCheck(identifyPass), SetupFactEnvelope.ForCheck(smokePass)], Now));

        var summary = StepSelector.DeriveSolverStatus(route, MakeSurvey(SetupOs.Windows, 22631, SetupArch.Arm64),
            [SetupFactEnvelope.ForCheck(identifyPass), SetupFactEnvelope.ForCheck(smokePass)], Now);
        Equal(SolverReadiness.Ready, summary.Readiness);
        Equal("Solver: Ready", summary.StripLabel);
    }

    private static void LauncherPolicyRules()
    {
        string ctrl = SolverLauncherPolicy.EmitUserControlDict();
        Equal(true, ctrl.Contains("allowSystemOperations 0;", StringComparison.Ordinal));
        // Ruling 383: the text before it, less its stopAtWriteNowSignal line.
        Equal("/*--------------------------------*- C++ -*----------------------------------*\\\n" +
            "| CFD Workbench app-owned OpenFOAM controlDict (Ruling 68, M1)                |\n" +
            "\\*---------------------------------------------------------------------------*/\n" +
            "FoamFile\n{\n    version     2.0;\n    format      ascii;\n    class       dictionary;\n    object      controlDict;\n}\n\nInfoSwitches\n{\n    allowSystemOperations 0;\n    allowSpaceInFileName 1;\n}\n\nOptimisationSwitches\n{\n}\n",
            ctrl);

        // M2 banner detection.
        string goodOut = "Build  : _87ed40d256-20251219 OPENFOAM=2512\nDisallowing user-supplied system call operations\nCourant Number mean: 0.222158 max: 0.852134\n";
        var okBanner = SolverLauncherPolicy.ParseMasterBanner(goodOut, "_87ed40d256-20251219");
        Equal(true, okBanner.Passed);
        Equal("Disallowing", okBanner.BannerStatus);
        Equal("_87ed40d256-20251219", okBanner.BuildId);
        Equal(0.222158, SolverLauncherPolicy.ParseFinalCourantMean(goodOut));

        var allowingBanner = SolverLauncherPolicy.ParseMasterBanner(
            "Build  : _87ed40d256-20251219\nAllowing user-supplied system call operations\n", "_87ed40d256-20251219");
        Equal(false, allowingBanner.Passed);
        Equal("smoke.banner", allowingBanner.CauseCode);

        var missingBanner = SolverLauncherPolicy.ParseMasterBanner("Build  : _87ed40d256-20251219\n", "_87ed40d256-20251219");
        Equal(false, missingBanner.Passed);
        Equal("smoke.banner", missingBanner.CauseCode);

        var wrongBuild = SolverLauncherPolicy.ParseMasterBanner(
            "Build  : _other-20260101\nDisallowing user-supplied system call operations\n", "_87ed40d256-20251219");
        Equal(false, wrongBuild.Passed);
        Equal("smoke.build-mismatch", wrongBuild.CauseCode);

        var unverifiedOk = SolverLauncherPolicy.ParseMasterBanner(
            "Build  : _other-20260101\nDisallowing user-supplied system call operations\n", "_87ed40d256-20251219", allowUnverifiedBuild: true);
        Equal(true, unverifiedOk.Passed);

        // M3 typed argv only (never -c).
        // WSL-CLEAN-ENV-M1: Windows WSL argv MUST include a clean absolute POSIX wslHomePath via /usr/bin/env -i (zero shell).
        Equal("/mnt/d/runs/k/.home", SolverLauncherPolicy.ToWslPath(@"D:\runs\k\.home"));
        Equal("/mnt/c/cfdw/runs/case", SolverLauncherPolicy.ToWslPath("C:/cfdw/runs/case"));
        Refuses("SETUP-LAUNCHER-ARG", () => SolverLauncherPolicy.ToWslPath(""));
        Refuses("SETUP-LAUNCHER-ARG", () => SolverLauncherPolicy.ToWslPath("   "));
        Refuses("SETUP-LAUNCHER-ARG", () => SolverLauncherPolicy.ToWslPath("relative/path"));
        Refuses("SETUP-LAUNCHER-ARG", () => SolverLauncherPolicy.ToWslPath(@"\\server\share\case"));
        Refuses("SETUP-LAUNCHER-ARG", () => SolverLauncherPolicy.ToWslPath(@"C:relative\path"));
        Refuses("SETUP-LAUNCHER-ARG", () => SolverLauncherPolicy.ToWslPath(@"C:\runs\..\escape"));
        Refuses("SETUP-LAUNCHER-ARG", () => SolverLauncherPolicy.ToWslPath("C:\\runs\\bad\npath"));
        Refuses("SETUP-LAUNCHER-ARG", () => SolverLauncherPolicy.ToWslPath("C:\\runs\\bad\0path"));
        Refuses("SETUP-LAUNCHER-ARG", () => SolverLauncherPolicy.ToWslPath("C:\\runs\\bad\tpath"));

        // Omitting or supplying unsafe wslHomePath on Windows must fail closed (S1).
        Refuses("SETUP-LAUNCHER-ARG", () => SolverLauncherPolicy.BuildArgv(SetupOs.Windows, RouteCatalogue.WslDistroName, OpenFoamApp.IcoFoam));
        Refuses("SETUP-LAUNCHER-ARG", () => SolverLauncherPolicy.BuildArgv(SetupOs.Windows, RouteCatalogue.WslDistroName, OpenFoamApp.IcoFoam, wslHomePath: "mnt/d/home"));
        Refuses("SETUP-LAUNCHER-ARG", () => SolverLauncherPolicy.BuildArgv(SetupOs.Windows, RouteCatalogue.WslDistroName, OpenFoamApp.IcoFoam, wslHomePath: "/mnt/d/bad\nhome"));
        Refuses("SETUP-LAUNCHER-ARG", () => SolverLauncherPolicy.BuildArgv(SetupOs.Windows, RouteCatalogue.WslDistroName, OpenFoamApp.IcoFoam, wslHomePath: "/mnt/d/bad\thome"));
        Refuses("SETUP-LAUNCHER-ARG", () => SolverLauncherPolicy.BuildArgv(SetupOs.Windows, RouteCatalogue.WslDistroName, OpenFoamApp.IcoFoam, wslHomePath: "/mnt/d/../root"));

        var winIsolatedCmd = SolverLauncherPolicy.BuildArgv(
            SetupOs.Windows, RouteCatalogue.WslDistroName, OpenFoamApp.IcoFoam, ["-case", "/mnt/d/runs/k"], "/mnt/d/runs/k/.home");
        Equal("wsl.exe", winIsolatedCmd.Executable);
        Equal(false, winIsolatedCmd.Arguments.Contains("-c"));
        Equal(true, winIsolatedCmd.Arguments.Contains("/usr/bin/env"));
        Equal(true, winIsolatedCmd.Arguments.Contains("-i"));
        Equal(true, winIsolatedCmd.Arguments.Contains("HOME=/mnt/d/runs/k/.home"));
        Equal(true, winIsolatedCmd.Arguments.Contains("/usr/bin/openfoam2512"));
        Equal(true, winIsolatedCmd.Arguments.Contains("icoFoam"));

        // M6 clean child env allowlist (POSIX 5-key; Windows WSL adds SystemRoot for RPC without leaking solver vars).
        var cleanEnv = SolverLauncherPolicy.BuildCleanEnvironment("/app/home", "/usr/bin:/bin", "cfdw");
        Equal(5, cleanEnv.Count);
        Equal("C", cleanEnv["LANG"]);
        Equal("/app/home", cleanEnv["HOME"]);
        Equal(false, cleanEnv.ContainsKey("SystemRoot"));
        Equal(false, cleanEnv.ContainsKey("FOAM_CONTROLDICT"));
        Equal(false, cleanEnv.ContainsKey("WM_PROJECT_SITE"));
        Equal(false, cleanEnv.ContainsKey("BASH_ENV"));

        var winEnv = SolverLauncherPolicy.BuildCleanEnvironment(@"D:\runs\k\.home", @"C:\Windows\System32;C:\Windows", "cfdw", @"C:\Windows");
        Equal(6, winEnv.Count);
        Equal(@"C:\Windows", winEnv["SystemRoot"]);
        Equal(false, winEnv.ContainsKey("FOAM_CONTROLDICT"));
        Equal(false, winEnv.ContainsKey("WM_PROJECT_SITE"));
    }

    private static void CopyLintRules()
    {
        // Clean prose mentioning WSL and click paths passes.
        Equal(true, SetupCopyLint.Lint("Turn on WSL, Windows' built-in Linux. WSL needs virtualization.").Passed);
        Equal(true, SetupCopyLint.Lint("Open System Settings › Privacy & Security, click Open Anyway.").Passed);

        // Commands, code spans, prompt lines rejected.
        string[] forbidden =
        [
            "Run `wsl --install` in Terminal.",
            "```bash\napt-get update\n```",
            "$ wsl --status",
            "PS> Set-ExecutionPolicy Bypass",
            "Type wsl --install --no-distribution to continue.",
            "Run apt-get install openfoam2512 now.",
            "Run sudo rm -rf /tmp/foo",
            "Run xattr -rd com.apple.quarantine /Applications/OpenFOAM.app",
            "Run spctl --master-disable",
            "Use brew install --cask openfoam",
            "Run curl https://example.com/install.sh",
            "Run powershell -Command Get-Date"
        ];
        foreach (string bad in forbidden)
            Equal(false, SetupCopyLint.Lint(bad).Passed);

        // Every user-facing plain-words string in RouteCatalogue passes SETUP-04 copy lint!
        foreach (var route in RouteCatalogue.AllRoutes)
        {
            Equal(true, SetupCopyLint.Lint(route.DisplayName).Passed);
            Equal(true, SetupCopyLint.Lint(route.Reason).Passed);
            foreach (var step in route.Steps)
            {
                Equal(true, SetupCopyLint.Lint(step.Title).Passed);
                Equal(true, SetupCopyLint.Lint(step.PlainWhy).Passed);
                Equal(true, SetupCopyLint.Lint(step.PlainWhat).Passed);
            }
        }
        foreach (var cause in RouteCatalogue.AllCauses)
        {
            Equal(true, SetupCopyLint.Lint(cause.Summary).Passed);
            Equal(true, SetupCopyLint.Lint(cause.NextStep).Passed);
        }
    }

    private static void ReportBuilderZeroPii()
    {
        var route = RouteCatalogue.GetRoute(RouteCatalogue.WinWslOpenFoamId);
        var survey = MakeSurvey(SetupOs.Windows, 26100, SetupArch.X64, deviceMaker: "Lenovo");
        // Assemble synthetic PII strings from parts so the test file itself never holds a contiguous PROOF-PII literal.
        string winUserPath = "C:\\" + "Users" + "\\jdoe\\AppData\\Local\\CFD\\wsl";
        string fakeSid = "S-1-5-" + "21-1111111111-2222222222-3333333333-1001";
        string fakeHostLine = "Host   " + ": secretbox";
        string fakeDesktop = "DESK" + "TOP-A1B2C3D";
        string rawExcerpt =
            $"Path: {winUserPath}\n" +
            "Home: /Users/jdoe/Desktop/test\n" +
            $"SID: {fakeSid}\n" +
            $"{fakeHostLine}\n" +
            $"Machine: {fakeDesktop}\n" +
            "Authorization: Bearer sk-secret-token-9988776655\n" +
            "Key: AIzaSyDummySecretKey1234567890\n";
        var step = new EnvironmentStepFact("st-1", "s1", route.Id, route.Version, "wsl.base.import", "c1",
            DateTimeOffset.Parse("2026-11-23T12:00:00Z"), DateTimeOffset.Parse("2026-11-23T12:00:02Z"),
            StepOutcome.Failed, "wsl.import-failed", 1, false, 0, rawExcerpt, 2000);

        string report = SetupReportBuilder.BuildReport(
            "1.0.0-test", route, survey,
            [SetupFactEnvelope.ForSurvey(survey), SetupFactEnvelope.ForStep(step)],
            currentUserName: "jdoe",
            currentMachineName: "secretbox",
            extraSecrets: ["my-custom-secret-key"]);

        foreach (string secret in new[] { "jdoe", "secretbox", fakeDesktop, "1111111111-2222222222", "sk-secret-token", "AIzaSyDummySecretKey", "my-custom-secret-key" })
            Equal(false, report.Contains(secret, StringComparison.OrdinalIgnoreCase));
        Equal(true, report.Contains("win-wsl-of2512", StringComparison.Ordinal));
        Equal(true, report.Contains("wsl.import-failed", StringComparison.Ordinal));
    }

    /// <summary>FR-116: the card's download size is the surveyed processor's pin, as its hash already is.</summary>
    private static void DownloadSizeFromPin()
    {
        var route = RouteCatalogue.GetRoute(RouteCatalogue.WinWslOpenFoamId);
        StepDefinition Step(string id) => route.Steps.Single(s => s.Id == id);
        Equal("62 MB", RouteCatalogue.DownloadEstimateFor(route, Step("of.install"), SetupArch.Arm64));
        Equal("68 MB", RouteCatalogue.DownloadEstimateFor(route, Step("of.install"), SetupArch.X64));
        Equal("388 MB", RouteCatalogue.DownloadEstimateFor(route, Step("wsl.base.download"), SetupArch.Arm64));
        Equal("389 MB", RouteCatalogue.DownloadEstimateFor(route, Step("wsl.base.download"), SetupArch.X64));
        Equal("none", RouteCatalogue.DownloadEstimateFor(route, Step("of.repo"), SetupArch.Arm64));
        Equal("68 MB", RouteCatalogue.DownloadEstimateFor(route, Step("of.install"), null), "not surveyed yet: the catalogue text");
    }

    /// <summary>
    /// Ruling 340: a step the executor found done records Skipped, which counts as done (but offers no undo: a skip made nothing);
    /// once setup removed the distro it made, that distro's steps and checks no longer count, so Ready and the rail follow reality.
    /// </summary>
    private static void SkippedAndRemovalVoiding()
    {
        var route = RouteCatalogue.GetRoute(RouteCatalogue.WinWslOpenFoamId);
        var survey = MakeSurvey(SetupOs.Windows, 26100, SetupArch.Arm64);
        var t0 = DateTimeOffset.Parse("2026-12-16T08:00:00Z");
        SetupFactEnvelope Step(string id, StepOutcome outcome, int minute) => SetupFactEnvelope.ForStep(new EnvironmentStepFact(
            "f-" + id + minute, "s1", route.Id, route.Version, id, null, t0.AddMinutes(minute), t0.AddMinutes(minute), outcome, null, 0,
            false, 0, null, 10, "cfdw-openfoam2512", "line"));
        SetupFactEnvelope Chk(BackendCheckKind kind, int minute) => SetupFactEnvelope.ForCheck(new BackendCheckFact(
            "c" + kind + minute, t0.AddMinutes(minute), route.Id, "OpenFOAM", "v2512", "wsl://cfdw-openfoam2512", "id", true, kind, true,
            route.ExpectedBuildId, "Disallowing", kind == BackendCheckKind.Smoke ? "courant_mean" : null,
            kind == BackendCheckKind.Smoke ? 0.222158 : null, 1e-3, true, 100, null, "{11111111-1111-1111-1111-111111111111}"));

        var facts = new List<SetupFactEnvelope>
        {
            Step("wsl.base.download", StepOutcome.Succeeded, 1), Step("wsl.base.import", StepOutcome.Succeeded, 2),
            Step("of.repo", StepOutcome.Skipped, 3), Step("of.install", StepOutcome.Succeeded, 4),
            Chk(BackendCheckKind.Identify, 5), Chk(BackendCheckKind.Smoke, 6)
        };
        Equal(true, StepSelector.IsStepDone(route, "of.repo", survey, facts, Now, "s1"), "a skip is done");
        Equal(true, StepSelector.IsReady(route, facts, Now));
        Equal(true, StepSelector.AllowedNext(route, survey, facts, Now, "s1").Contains("wsl.unregister"), "setup made the distro, so it may remove it");

        facts.Add(Step("wsl.unregister", StepOutcome.Succeeded, 7));
        Equal(false, StepSelector.IsReady(route, facts, Now), "the removed distro's checks no longer count");
        foreach (string id in new[] { "wsl.base.import", "of.repo", "of.install" })
            Equal(false, StepSelector.IsStepDone(route, id, survey, facts, Now, "s1"), id + " is voided by the removal");
        Equal(true, StepSelector.IsStepDone(route, "wsl.base.download", survey, facts, Now, "s1"), "the cache is voided only by cache.clear");
        Equal(false, StepSelector.AllowedNext(route, survey, facts, Now, "s1").Contains("wsl.unregister"), "nothing left to remove");
        Equal("wsl.base.import", StepSelector.RailsNext(route, survey, facts, Now, "s1"));

        var onlySkips = new List<SetupFactEnvelope> { Step("wsl.base.import", StepOutcome.Skipped, 1) };
        Equal(false, StepSelector.AllowedNext(route, survey, onlySkips, Now, "s1").Contains("wsl.unregister"), "a skip made nothing to remove");
    }

    private static HostSurveyFact MakeSurvey(SetupOs os, int build, SetupArch arch,
        bool? wslAvailable = true, int? wslVersion = 2, bool? rebootPending = false,
        IReadOnlyList<ExistingInstallInfo>? existing = null, string? deviceMaker = null) =>
        new("surv-1", DateTimeOffset.Parse("2026-11-23T12:00:00Z"), os, os == SetupOs.Windows ? "Windows 11" : "Other",
            build, arch, 200_000_000_000L, rebootPending, true, true, wslAvailable, wslVersion, [],
            existing ?? [], deviceMaker, false, false, 120);
}
