using System.Reflection;
using System.Text;
using CfdWorkbench.Analysis.SolverSetup;
using CfdWorkbench.Core.SolverSetup;
using CfdWorkbench.Tests.Shared;
using static CfdWorkbench.Analysis.Tests.AnalysisChecks;

namespace CfdWorkbench.Analysis.Tests;

/// <summary>
/// Ruling 340 (FR-113): the guided setup's step executor, driven end to end over stub actions. The stub is a small fake computer:
/// a WSL distro list, a fake file system per distro answering only the typed commands of <see cref="SetupCommands"/>, and real
/// files in a scratch cache. Nothing here touches WSL, the network or %LOCALAPPDATA%.
/// </summary>
internal static class SetupExecutorTests
{
    private const string Scratch = SetupExecutorOptions.ScratchPrefix + "stub";

    internal static void Run()
    {
        Check("SetupExecutor_Stub_CleanComputer_EveryStepRunsOnce_Ready", CleanComputerReady);
        Check("SetupExecutor_Stub_StopAtEachStep_ResumeSkipsWhatIsDone", StopAtEachStepThenResume);
        Check("SetupExecutor_Stub_FailedOrCancelledRun_RemovesOnlyWhatThatRunMade", FailedRunRemovesOnlyItsOwn);
        Check("SetupExecutor_Stub_ExistingTargetName_RefusedAndUntouched", ExistingTargetRefused);
        Check("SetupExecutor_Stub_HandInstalledDistro_UsedReadOnly_NeverChanged", HandInstalledUsedReadOnly);
        Check("SetupExecutor_Stub_LowDisk_RefusedBeforeTheDownload", LowDiskRefused);
        Check("SetupExecutor_Stub_WslNotEnabled_OneElevatedStep_RestartThenResume", WslNotEnabledPlan);
        Check("SetupExecutor_Stub_WslDefaultVersionOneOrUnknown_NoPrompt_Ready_OnlyWithAVersion2Linux", DefaultVersionDoesNotCount);
        Check("SetupExecutor_Stub_StatusSaysOnBeforeTheRestart_NothingDownloaded_UntilWindowsRestarted", NotReadyBeforeTheRestart);
        Check("SetupExecutor_Stub_RestartedAndWslStillOff_StepOneAgain_NotAnotherRestart", RestartedAndStillOff);
        Check("SetupExecutor_Stub_VirtualMachineServiceAbsent_TurnedOnBeforeTheDownload", VirtualMachineServiceAbsent);
        Check("SetupExecutor_Stub_WslBlockedByTheOrganisation_SaysSoBeforeThePrompt_AndNamesNoOtherSolver", BlockedByOrganisation);
        Check("SetupExecutor_Stub_WslDoesNotAnswer_NoPrompt_SaysSo_AndReadyIsKept", SilentWsl);
        Check("SetupExecutor_Stub_InterruptedPackages_RepairedOnce_LockedAndBrokenNamed", InstallHeals);
        Check("SetupExecutor_Stub_WatchedRun_NoClockEndsAWait_LockIsSaid_StopEndsIt", WatchedWaits);
        Check("SetupExecutor_Stub_LinuxReplacedInTheSameFolder_NeverRemovedNorUsed", ReplacedInTheSameFolder);
        Check("SetupExecutor_Stub_Removal_LeavesAFolderThatHoldsAnythingElse", ForeignFilesStay);
        Check("SetupExecutor_Stub_StoppedAfterTheMark_IsProvenAndMadeAgain", StoppedAfterTheMark);
        Check("SetupExecutor_Stub_LinuxOfAnOlderApp_IsUsedButNeverWrittenNorRemoved", OlderLinuxWithoutMark);
        Check("SetupExecutor_Stub_OldImportReplacedByHand_NothingIsWrittenIntoIt", OldImportReplacedByHand);
        Check("SetupExecutor_Stub_CopyOfSetupsLinux_IsNeverSetups", CopyIsNeverSetups);
        Check("SetupExecutor_Stub_ReplacedBetweenTwoCommands_IsNeitherMarkedNorWrittenNorRemoved", ReplacedBetweenCommands);
        Check("SetupExecutor_Stub_MarkCannotBeRead_IsItsOwnCause", MarkCannotBeRead);
        Check("SetupExecutor_Stub_EveryImport_RecordsHowLongItsIdWasUnread", ImportRecordsTheUnreadTime);
        Check("SetupExecutor_Stub_LinuxReplacedBetweenTwoLooks_OldTestsDropped_TestedAgain", ReplacedBetweenLooks);
        Check("SetupExecutor_Stub_RunAll_LinuxReplacedBetweenStartAndTest_IsNotReady", ReplacedBetweenStartAndTest);
        Check("SetupExecutor_Stub_EveryReaderOfTheRecord_FourRegistrations", EveryReaderFourRegistrations);
        Check("SetupExecutor_Stub_StopIsLookedAtBeforeEveryStep", StopBeforeEveryStep);
        Check("SetupExecutor_Stub_WatchedRemoval_SaysThatItCannotBeStopped", WatchedRemoval);
        Check("SetupExecutor_Stub_IndexNotReached_IsANetworkFault_NotAVersionGone", IndexNotReached);
        Check("SetupExecutor_Stub_KeptImageAndLittleDisk_RefusedBeforeTheImport", KeptImageLittleDisk);
        Check("SetupExecutor_EveryCatalogueStep_HasAnExecutorPath_AndEveryAdapterACaller", EveryStepHasAnExecutorPath);
        Check("SetupExecutor_TypedCommands_ShownEqualsRun_SigningKeyFingerprint", TypedCommandsAndKey);
        Check("SetupExecutor_ServiceForACheck_HasNoRealActions", ServiceForACheckHasNoRealActions);
        Check("SetupExecutor_Stub_KeyFileWithASecondKey_RefusedAndNothingWritten", SecondKeyRefused);
        Check("SetupExecutor_Stub_NameTakenAfterTheSurvey_OrReplacedByHand_NeverUnregistered", NameTakenLaterNeverUnregistered);
        Check("SetupExecutor_ElevatedStep_StartsSystem32WslByFullPath", ElevatedStartByFullPath);
        Check("SetupExecutor_Stub_ImageHeldAgainstWritesFromItsCheckThroughTheImport", ImageHeldThroughImport);
        Check("SetupExecutor_Stub_CommonPackage_HashPinnedLikeTheMainPackage", CommonPackagePinned);
        Check("SetupExecutor_Stub_FactsAndReports_HoldNoLocalPath", NoLocalPathInFacts);
        Check("SetupExecutor_Stub_PackageCheck_ReadOnly_MatchesThePinsOrSaysWhich", PackageCheckReadOnly);
        if (OperatingSystem.IsWindows())
        {
            Check("SetupExecutor_RealActions_OtherDistro_OnlyReadOnlyRootCommands", OtherDistroReadOnly);
            Check("SetupExecutor_RealActions_RemovalOfAnUnprovenRegistration_StartsNothing", RealRemovalNeedsTheRegistration);
        }
        SetupExecutorLiveProof.Run();
    }

    // ---- scenarios ------------------------------------------------------------------------------------------------------------

    private static void CleanComputerReady()
    {
        using var t = new Trial(Scratch);
        var result = t.Run();
        Equal(SetupRunOutcome.Ready, result.Outcome, Lines(result));
        string[] expected = ["survey.win", "wsl.enable", "os.restart", "wsl.base.download", "wsl.base.import", "of.repo", "of.install", "of.identify", "smoke.openfoam"];
        Equal(string.Join(",", expected), string.Join(",", result.Steps.Select(s => s.StepId)), "every catalogue step reports, in order");
        Equal("Succeeded,Skipped,Skipped,Succeeded,Succeeded,Succeeded,Succeeded,Succeeded,Succeeded",
            string.Join(",", result.Steps.Select(s => s.Outcome)), Lines(result));
        var download = result.Steps.Single(s => s.StepId == "wsl.base.download");
        Equal(t.ImagePin.SizeBytes, download.Bytes, "the download records its bytes");
        Require(download.Message.Contains("388 MB downloaded.", StringComparison.Ordinal), download.Message);
        Equal(63_200_000L, result.Steps.Single(s => s.StepId == "of.install").Bytes, "of.install records apt's own count");

        // Each step's time, bytes and outcome are on the normal path: one terminal fact per step, with a duration and the shown line.
        var facts = t.Store.ReadAll().Where(f => f.Step is not null).Select(f => f.Step!).ToList();
        foreach (string id in expected)
        {
            var terminal = facts.Last(f => f.StepId == id);
            Require(terminal.Outcome != StepOutcome.Started && terminal.DurationMs is not null && !string.IsNullOrEmpty(terminal.Message),
                $"{id}: terminal fact with time and message ({terminal.Outcome}, {terminal.DurationMs}, '{terminal.Message}')");
        }
        Equal(0, StepSelector.FindOpenAttempts(t.Store.ReadAll()).Count, "no attempt left open");
        Require(StepSelector.IsReady(t.Route, t.Store.ReadAll(), SetupExecutor.ReadingFrom(t.World)), "Ready derives from the executor's checks");
        Equal(SetupScreenKind.Ready, SolverSetupProjection.Build(t.Route, t.World.Survey(), t.Store.ReadAll(), SetupExecutor.ReadingFrom(t.World), "sess-1").Screen);
        Equal(Scratch, string.Join(",", t.World.DistroNames()), "the one distro made is the target");
        Equal(false, File.Exists(t.CachedImage), "the cached image goes once setup is complete");
        Equal(0, t.World.ElevationCalls, "nothing elevated when WSL is on");
        Equal(1, t.World.Calls.Count(c => c.StartsWith("download ", StringComparison.Ordinal)), "one download");

        // A second run finds everything done: every step skips by its own check, nothing runs twice.
        var again = t.Run("sess-2");
        Equal(SetupRunOutcome.Ready, again.Outcome, Lines(again));
        Require(again.Steps.Skip(1).All(s => s.Outcome == StepOutcome.Skipped), Lines(again));
        Equal(1, t.World.Calls.Count(c => c.StartsWith("download ", StringComparison.Ordinal)), "no second download");
        Equal(1, t.World.Calls.Count(c => c.StartsWith("import ", StringComparison.Ordinal)), "no second import");
    }

    private static void StopAtEachStepThenResume()
    {
        foreach (string stop in new[] { "wsl.base.download", "wsl.base.import", "of.repo", "of.install", "of.identify", "smoke.openfoam" })
        {
            using var t = new Trial(Scratch);
            t.World.StopAfter = stop;
            var hung = t.Executor().RunAsync("sess-1", _ => true);
            Require(t.World.Stopped.Task.Wait(TimeSpan.FromSeconds(20)), $"{stop}: the stub reached its stop");
            Require(!hung.IsCompleted, $"{stop}: the stopped run is still parked (a killed process)");

            // The kill: the store as the stopped process left it, with the stopped step's attempt still open.
            string resumedStore = Path.Combine(t.Root, "store-after-stop");
            Directory.CreateDirectory(resumedStore);
            File.Copy(Path.Combine(t.Store.DirectoryPath, "setup-facts.jsonl"), Path.Combine(resumedStore, "setup-facts.jsonl"));
            var store = new SetupFactStore(resumedStore);
            Equal(stop, StepSelector.FindOpenAttempts(store.ReadAll()).Single().StepId, $"{stop}: the stop left its attempt open");

            t.World.StopAfter = null;
            var resumed = new SetupExecutor(store, t.World, t.Options).RunAsync("sess-2", _ => true).GetAwaiter().GetResult();
            if (stop == "wsl.base.import")
            {
                // Killed inside WSL's own import, before setup's mark: nobody can prove whose that Linux is, so it stays and the person is told.
                Equal("wsl.not-proven", resumed.Last!.CauseCode, Lines(resumed));
                Equal(SetupRunCopy.NotProven(Scratch), resumed.Last.Message);
                Equal(0, t.World.Unregistered.Count, "nothing is removed without its proof");
                continue;
            }
            Equal(SetupRunOutcome.Ready, resumed.Outcome, stop + ": " + Lines(resumed));
            Require(store.ReadAll().Any(f => f.Step is { Outcome: StepOutcome.Interrupted } s && s.StepId == stop), $"{stop}: closed as Interrupted on resume");

            int stopIndex = Array.IndexOf(t.Route.Steps.Select(s => s.Id).ToArray(), stop);
            foreach (var before in resumed.Steps.Where(s => s.StepNumber - 1 < stopIndex && s.StepId != "survey.win"))
                Equal(StepOutcome.Skipped, before.Outcome, $"{stop}: {before.StepId} was done before the stop, so it skips");
            var again = resumed.Steps.Single(s => s.StepId == stop);
            // A step whose work landed before the stop finds it by its own check; an import cut short is setup's own, so it is
            // removed and made again; a check's fact never landed, so the check runs again.
            var want = stop switch
            {
                "wsl.base.download" or "of.repo" or "of.install" => StepOutcome.Skipped,
                _ => StepOutcome.Succeeded
            };
            Equal(want, again.Outcome, $"{stop}: {again.Message}");
            Equal(1, t.World.Calls.Count(c => c.StartsWith("download ", StringComparison.Ordinal)), $"{stop}: downloaded once");
            Require(t.World.Unregistered.All(n => n == Scratch), $"{stop}: only the target was ever removed: {string.Join(",", t.World.Unregistered)}");
            Equal(0, t.World.Unregistered.Count, $"{stop}: nothing was removed");
            Equal(Scratch, string.Join(",", t.World.DistroNames()), $"{stop}: one distro at the end");
        }
    }

    private static void FailedRunRemovesOnlyItsOwn()
    {
        // (a) of.install fails in the run that imported the distro: that run removes its distro, and only it.
        using (var t = new Trial(Scratch, "Ubuntu-24.04", RouteCatalogue.LegacyArm64WslDistroName))
        {
            t.World.FailStep = "of.install";
            var result = t.Run();
            Equal(SetupRunOutcome.Stopped, result.Outcome, Lines(result));
            var last = result.Last!;
            Equal("of.install", last.StepId);
            Equal(StepOutcome.Failed, last.Outcome);
            Equal("apt.version-gone", last.CauseCode, last.Message);
            Require(last.Message.Contains(SetupRunCopy.RemovedByRun(Scratch), StringComparison.Ordinal), last.Message);
            Equal(Scratch, string.Join(",", t.World.Unregistered), "only this run's distro was removed");
            Equal("Ubuntu-24.04," + RouteCatalogue.LegacyArm64WslDistroName, string.Join(",", t.World.DistroNames()), "the others are untouched");
            Require(t.World.Calls.Where(c => c.StartsWith("root ", StringComparison.Ordinal)).All(c => c.StartsWith("root " + Scratch + " ", StringComparison.Ordinal)),
                "no command ran in any other distro");
            Require(File.Exists(t.CachedImage), "the checked download stays for the next try");
            var lastStepFact = t.Store.ReadAll().Last(f => f.Step is not null).Step!;
            Equal("of.install", lastStepFact.StepId, "the failure is the last fact the window reads");
            Equal(SetupScreenKind.FailedKnown, SolverSetupProjection.Build(t.Route, t.World.Survey(), t.Store.ReadAll(), SetupExecutor.ReadingFrom(t.World), "sess-1").Screen);
        }

        // (b) the distro came from an earlier run; this run fails at of.repo and made nothing, so it removes nothing.
        using (var t = new Trial(Scratch))
        {
            var first = t.Executor().RunAsync("sess-1", step => step.Id != "of.repo").GetAwaiter().GetResult();
            Equal(SetupRunOutcome.Paused, first.Outcome, Lines(first));
            t.World.FailStep = "of.repo";
            var second = t.Run("sess-2");
            Equal(SetupRunOutcome.Stopped, second.Outcome, Lines(second));
            Equal("apt.unreachable", second.Last!.CauseCode, second.Last.Message);
            Equal(0, t.World.Unregistered.Count, "this run made nothing, so it removed nothing");
            Equal(Scratch, string.Join(",", t.World.DistroNames()));
        }

        // (c) cancelled during of.repo in the run that imported: the run removes its distro and says so.
        using (var t = new Trial(Scratch))
        {
            using var cts = new CancellationTokenSource();
            t.World.HangUntilCancelled = "of.repo";
            var running = t.Executor().RunAsync("sess-1", _ => true, cancellationToken: cts.Token);
            Require(t.World.Stopped.Task.Wait(TimeSpan.FromSeconds(20)), "reached of.repo");
            cts.Cancel();
            var result = running.GetAwaiter().GetResult();
            Equal(SetupRunOutcome.Cancelled, result.Outcome, Lines(result));
            Equal(StepOutcome.Interrupted, result.Last!.Outcome);
            Require(result.Last.Message.StartsWith(SetupRunCopy.StoppedByYou, StringComparison.Ordinal) &&
                    result.Last.Message.Contains(SetupRunCopy.RemovedByRun(Scratch), StringComparison.Ordinal), result.Last.Message);
            Equal(Scratch, string.Join(",", result.RemovedByCleanup));
            Equal(0, t.World.DistroNames().Count, "nothing of this run is left");
            Equal(0, StepSelector.FindOpenAttempts(t.Store.ReadAll()).Count, "the cancelled attempt is closed");
        }
    }

    private static void ExistingTargetRefused()
    {
        using var t = new Trial(Scratch, Scratch);
        var result = t.Run();
        Equal(SetupRunOutcome.Stopped, result.Outcome, Lines(result));
        Equal("wsl.base.download", result.Last!.StepId, "stopped before anything is downloaded");
        Equal(StepOutcome.Refused, result.Last.Outcome);
        Equal("wsl.name-taken", result.Last.CauseCode);
        Equal(SetupRunCopy.NameTaken(Scratch), result.Last.Message);
        Require(!t.World.Calls.Any(c => c.StartsWith("download ", StringComparison.Ordinal) || c.StartsWith("import ", StringComparison.Ordinal) ||
                                         c.StartsWith("root ", StringComparison.Ordinal)), string.Join("\n", t.World.Calls));
        Equal(0, t.World.Unregistered.Count, "never removed");

        var removal = t.Executor().RemoveAsync("sess-1").GetAwaiter().GetResult();
        Equal(StepOutcome.Refused, removal.Steps[0].Outcome, removal.Steps[0].Message);
        Equal(SetupRunCopy.NotMadeBySetup(Scratch), removal.Steps[0].Message);
        Equal(0, t.World.Unregistered.Count, "Remove never removes a distro setup did not make");
        Equal(Scratch, string.Join(",", t.World.DistroNames()));
    }

    private static void HandInstalledUsedReadOnly()
    {
        // The product's name is absent; the developer laptop's hand-installed -arm64 distro qualifies (Ruling 339).
        using var t = new Trial(RouteCatalogue.WslDistroName, "Ubuntu-24.04", RouteCatalogue.LegacyArm64WslDistroName);
        t.World.PreInstall(RouteCatalogue.LegacyArm64WslDistroName);
        var result = t.Run();
        Equal(SetupRunOutcome.Ready, result.Outcome, Lines(result));
        foreach (string id in new[] { "wsl.base.download", "wsl.base.import", "of.repo", "of.install" })
        {
            var step = result.Steps.Single(s => s.StepId == id);
            Equal(StepOutcome.Skipped, step.Outcome, id);
            Equal(SetupRunCopy.HandInstalled(RouteCatalogue.LegacyArm64WslDistroName), step.Message, id);
        }
        Equal(RouteCatalogue.LegacyArm64WslDistroName, result.SolverDistro);
        string[] readOnly = [string.Join(' ', SetupCommands.InstalledQuery), string.Join(' ', SetupCommands.IndexEntry), string.Join(' ', SetupCommands.CommonIndexEntry)];
        var sent = t.World.Calls.Where(c => c.StartsWith("root ", StringComparison.Ordinal)).ToList();
        Require(sent.Count > 0 && sent.All(c => readOnly.Any(r => c.EndsWith(" " + r, StringComparison.Ordinal))),
            "only read-only queries reach a hand-installed distro:\n" + string.Join("\n", sent));
        Require(!t.World.Calls.Any(c => c.StartsWith("download ", StringComparison.Ordinal) || c.StartsWith("import ", StringComparison.Ordinal)), "nothing made");
        Equal(0, t.World.Unregistered.Count);

        var removal = t.Executor().RemoveAsync("sess-1").GetAwaiter().GetResult();
        Equal(StepOutcome.Skipped, removal.Steps[0].Outcome, "the product's own name is absent: nothing to remove");
        Equal(0, t.World.Unregistered.Count, "Remove leaves the hand-installed distro alone");
    }

    private static void LowDiskRefused()
    {
        foreach (long? free in new long?[] { 1_000_000_000L, null })
        {
            using var t = new Trial(Scratch);
            t.World.Free = free;
            var result = t.Run();
            Equal(SetupRunOutcome.Stopped, result.Outcome, Lines(result));
            Equal("wsl.base.download", result.Last!.StepId);
            Equal(StepOutcome.Refused, result.Last.Outcome);
            Equal("disk.low", result.Last.CauseCode);
            Equal(free is null ? SetupRunCopy.DiskUnknown : SetupRunCopy.DiskLow(t.Route.RequiredDiskBytes, free.Value), result.Last.Message);
            Require(!t.World.Calls.Any(c => c.StartsWith("download ", StringComparison.Ordinal)), "refused before the download");
        }
    }

    private static void WslNotEnabledPlan()
    {
        using var t = new Trial(Scratch);
        t.World.WslOn = false;
        var first = t.Run();
        Equal(SetupRunOutcome.NeedsRestart, first.Outcome, Lines(first));
        Equal(1, t.World.ElevationCalls, "the one elevated step ran once");
        var enable = first.Steps.Single(s => s.StepId == "wsl.enable");
        Equal(StepOutcome.NeedsRestart, enable.Outcome);
        Equal(SetupRunCopy.WslTurnedOn, enable.Message);
        Require(t.Store.ReadAll().Any(f => f.Step is { StepId: "wsl.enable", Outcome: StepOutcome.NeedsRestart, ElevationUsed: true }), "the fact says elevation was used");
        Require(!t.World.Calls.Any(c => c.StartsWith("download ", StringComparison.Ordinal)), "nothing downloaded before the restart");
        Equal(SetupScreenKind.NeedsRestart, SolverSetupProjection.Build(t.Route, t.World.Survey(), t.Store.ReadAll(), SetupExecutor.ReadingFrom(t.World), "sess-1").Screen);

        // Before the restart: Windows is never asked twice, and the restart step stops the run. Setup never restarts Windows.
        t.World.RebootPending = true;
        var waiting = t.Run("sess-1");
        Equal(SetupRunOutcome.NeedsRestart, waiting.Outcome, Lines(waiting));
        Equal(StepOutcome.Skipped, waiting.Steps.Single(s => s.StepId == "wsl.enable").Outcome);
        Equal(SetupRunCopy.RestartNeeded, waiting.Last!.Message);
        Equal("os.restart", waiting.Last.StepId);
        Equal(1, t.World.ElevationCalls, "no second prompt");

        // After the restart (the user's act): WSL 2 is on, and setup resumes from the download.
        t.World.WslOn = true;
        t.World.RebootPending = false;
        t.World.RestartWindows();
        var resumed = t.Run("sess-3");
        Equal(SetupRunOutcome.Ready, resumed.Outcome, Lines(resumed));
        Equal(1, t.World.ElevationCalls);

        // Choosing No in Windows' prompt: declined, nothing else runs.
        using var no = new Trial(Scratch);
        no.World.WslOn = false;
        no.World.DeclineElevation = true;
        var declined = no.Run();
        Equal(SetupRunOutcome.Stopped, declined.Outcome);
        Equal(StepOutcome.Declined, declined.Last!.Outcome);
        Equal("win.uac-declined", declined.Last.CauseCode);
        Equal(1, no.World.Calls.Count, "only the prompt: " + string.Join(",", no.World.Calls));
    }

    /// <summary>
    /// Setup imports with <c>--version 2</c>, so WSL's default version does not count (SETUP r1, S2 and S19). What counts is the Linux
    /// that was made: the survey after the import must list it as version 2, else the step fails and the Linux is removed.
    /// </summary>
    private static void DefaultVersionDoesNotCount()
    {
        foreach (int? version in new int?[] { 1, null })
        {
            using var t = new Trial(RouteCatalogue.WslDistroName);
            t.World.DefaultVersion = version;
            var result = t.Run();
            Equal(SetupRunOutcome.Ready, result.Outcome, $"default version {version?.ToString() ?? "unknown"}: {Lines(result)}");
            Equal(0, t.World.ElevationCalls, "WSL works, so Windows is not asked");
        }

        using var one = new Trial(Scratch);
        one.World.DefaultVersion = 1;
        one.World.ImportedVersion = 1;
        var refused = one.Run();
        Equal("wsl.base.import", refused.Last!.StepId, "a Linux made as version 1 goes no further: " + Lines(refused));
        Equal(StepOutcome.Failed, refused.Last.Outcome);
        Equal("wsl.import-failed", refused.Last.CauseCode);
        Equal(0, one.World.DistroNames().Count, "and it is removed");
    }

    private static void NotReadyBeforeTheRestart()
    {
        // The hardest case: the installed WSL answers, its service is there and Windows reports no pending restart.
        foreach (bool pending in new[] { false, true })
        {
            using var t = new Trial(Scratch);
            t.World.WslOn = false;
            Equal(SetupRunOutcome.NeedsRestart, t.Run().Outcome);
            t.World.WslOn = true;
            t.World.RebootPending = pending;
            for (int i = 0; i < 3; i++)
            {
                var early = t.Run("sess-early-" + i);
                Equal(SetupRunOutcome.NeedsRestart, early.Outcome, $"look {i}, pending {pending}: {Lines(early)}");
                Equal(SetupScreenKind.NeedsRestart, SolverSetupProjection.Build(t.Route, t.World.Survey(), t.Store.ReadAll(), SetupExecutor.ReadingFrom(t.World), "sess-early-" + i).Screen);
            }
            Equal(1, t.World.Calls.Count, "only the one prompt, nothing downloaded: " + string.Join(",", t.World.Calls));
            t.World.RestartWindows();
            // Another update can keep the pending sign set for ever; one restart since the note is enough.
            Equal(SetupRunOutcome.Ready, t.Run("sess-after").Outcome);
            Equal(1, t.World.ElevationCalls);
        }

        // WSL turned on by hand and not restarted: no note of setup's, but Windows says that a restart is pending and no Linux exists.
        using var hand = new Trial(Scratch);
        hand.World.RebootPending = true;
        var first = hand.Run();
        Equal(SetupRunOutcome.NeedsRestart, first.Outcome, Lines(first));
        Equal(0, hand.World.Calls.Count, string.Join(",", hand.World.Calls));
        hand.World.RestartWindows();
        Equal(SetupRunOutcome.Ready, hand.Run("sess-2").Outcome, "the pending sign alone never asks for a second restart");
    }

    private static void RestartedAndStillOff()
    {
        using var t = new Trial(Scratch);
        t.World.WslOn = false;
        t.Run();
        t.World.RestartWindows();
        var survey = t.World.Survey();
        Equal("wsl.enable", SolverSetupProjection.Build(t.Route, survey, t.Store.ReadAll(), SetupExecutor.ReadingFrom(t.World), "sess-2").CurrentCard?.StepId, "the window offers step 1 again");
        var again = t.Run("sess-2");
        Equal("wsl.enable", again.Last!.StepId, Lines(again));
        Equal(2, t.World.ElevationCalls);
    }

    /// <summary>
    /// Ruling 441 D4: where an organisation turns WSL off, setup stops before Windows' prompt and says plainly that the 3D solve needs WSL
    /// and what works without it. No cause sends a person to a solver the app cannot set up.
    /// </summary>
    private static void BlockedByOrganisation()
    {
        using var t = new Trial(Scratch);
        t.World.WslOn = false;
        t.World.WslBlockedByPolicy = true;
        var result = t.Run();
        Equal(StepOutcome.Refused, result.Last!.Outcome, Lines(result));
        Equal("win.policy-blocked", result.Last.CauseCode);
        Equal(0, t.World.Calls.Count, "Windows is not asked: " + string.Join(",", t.World.Calls));
        string next = SolverSetupProjection.Build(t.Route, t.World.Survey(), t.Store.ReadAll(), SetupExecutor.ReadingFrom(t.World), "sess-1").NextStepText ?? "";
        Require(next.Contains("3D solve needs WSL", StringComparison.Ordinal) && next.Contains("work without it", StringComparison.Ordinal), next);
        foreach (var cause in RouteCatalogue.AllCauses)
            Require(!cause.NextStep.Contains("SU2", StringComparison.Ordinal), $"{cause.Code} names a solver the app does not set up: {cause.NextStep}");
    }

    private static void SilentWsl()
    {
        using var t = new Trial(Scratch);
        t.World.Silent = true;
        var early = SolverSetupProjection.Build(t.Route, t.World.Survey(), [SetupFactEnvelope.ForSurvey(t.World.Survey())], SetupExecutor.ReadingFrom(t.World), "sess-0");
        Equal("wsl.no-answer", early.CauseCode, "the window says so before anything is started");
        var silent = t.Run();
        Equal(StepOutcome.Refused, silent.Last!.Outcome, Lines(silent));
        Equal("wsl.no-answer", silent.Last.CauseCode);
        Equal(0, t.World.Calls.Count, "no prompt, no download: " + string.Join(",", t.World.Calls));
        t.World.Silent = false;
        Equal(SetupRunOutcome.Ready, t.Run("sess-2").Outcome, "and it goes on when WSL answers");

        t.World.Silent = true;
        int before = t.World.Calls.Count;
        Equal("wsl.no-answer", t.Run("sess-3").Last!.CauseCode);
        Equal("wsl.no-answer", SolverSetupProjection.Build(t.Route, t.World.Survey(), t.Store.ReadAll(), SetupExecutor.ReadingFrom(t.World), "sess-3").CauseCode, "not confirmed is not Ready");
        var removal = t.Executor().RemoveAsync("sess-3").GetAwaiter().GetResult();
        Equal(SetupRunOutcome.Stopped, removal.Outcome, "setup cannot say that there is nothing to remove");
        Equal("wsl.no-answer", removal.Last!.CauseCode);
        Equal(before, t.World.Calls.Count, "nothing was asked or removed");
        Equal(Scratch, string.Join(",", t.World.DistroNames()));
        t.World.Silent = false;
        int tests = t.World.Calls.Count(c => c.StartsWith("smoke ", StringComparison.Ordinal));
        Equal(SetupRunOutcome.Ready, t.Run("sess-4").Outcome);
        Equal(tests, t.World.Calls.Count(c => c.StartsWith("smoke ", StringComparison.Ordinal)), "WSL answers again, and nothing has to be tested again");
    }

    private static void InstallHeals()
    {
        const string Interrupted = "E: dpkg was interrupted, you must manually run 'dpkg --configure -a' to correct the problem.";
        static int Count(Trial t, IReadOnlyList<string> argv) => t.World.Calls.Count(c => c.EndsWith(" " + string.Join(' ', argv), StringComparison.Ordinal));
        // A Linux of an earlier run whose install was cut short: finished, and installed once more, in the same run.
        Trial Earlier()
        {
            var t = new Trial(Scratch);
            Equal(SetupRunOutcome.Paused, t.Executor().RunAsync("sess-1", step => step.Id != "of.install").GetAwaiter().GetResult().Outcome);
            return t;
        }

        using (var t = Earlier())
        {
            t.World.InstallErrors.Enqueue(Interrupted);
            var result = t.Run("sess-2");
            Equal(SetupRunOutcome.Ready, result.Outcome, Lines(result));
            Equal(1, Count(t, SetupCommands.RepairPackages));
            Equal(2, Count(t, SetupCommands.AptGetInstall));
        }

        using (var t = Earlier())
        {
            t.World.InstallErrorAlways = Interrupted;
            var result = t.Run("sess-2");
            Equal("apt.broken", result.Last!.CauseCode, Lines(result));
            Equal(1, Count(t, SetupCommands.RepairPackages), "one repair, no loop");
            Equal(Scratch, string.Join(",", t.World.DistroNames()), "this run did not make it, so only the person removes it");
            Require(RouteCatalogue.GetCause("apt.broken").NextStep.Contains("Remove what setup installed", StringComparison.Ordinal), "and the text says how");
        }

        using (var t = Earlier())
        {
            t.World.InstallErrors.Enqueue("E: Could not get lock /var/lib/dpkg/lock-frontend. It is held by process 312 (unattended-upgr)");
            var locked = t.Run("sess-2");
            Equal(SetupRunOutcome.Ready, locked.Outcome, "setup waits for the lock and goes on: " + Lines(locked));
            Equal(0, Count(t, SetupCommands.RepairPackages), "a repair would only meet the same lock");
        }

        // Days between two runs: the index names packages Ubuntu has replaced. It is refreshed, the pin is checked again, then one more try.
        using (var t = Earlier())
        {
            t.World.InstallErrors.Enqueue("E: Failed to fetch http://ports.ubuntu.com/pool/main/o/openmpi/x.deb  404  Not Found");
            int updates = Count(t, SetupCommands.AptGetUpdate);
            var result = t.Run("sess-2");
            Equal(SetupRunOutcome.Ready, result.Outcome, Lines(result));
            Equal(updates + 1, Count(t, SetupCommands.AptGetUpdate));
        }

        using (var t = Earlier())
        {
            t.World.InstallErrors.Enqueue("E: Failed to fetch http://ports.ubuntu.com/pool/main/o/openmpi/x.deb  404  Not Found");
            t.World.OnUpdate = () => t.World.CommonSha = new string('0', 64);
            var result = t.Run("sess-2");
            Equal("download.hash-mismatch", result.Last!.CauseCode, "a refreshed index is checked against the pins before anything of it is installed: " + Lines(result));
            Equal(1, Count(t, SetupCommands.AptGetInstall));
        }
    }

    private static void WatchedWaits()
    {
        using (var unseen = new Trial(Scratch))
        {
            Equal(SetupRunOutcome.Ready, unseen.Run().Outcome);
            Require(unseen.World.Limits.Count > 0 && unseen.World.Limits.All(l => l > TimeSpan.Zero), "where nobody watches, every call has a limit");
        }

        using var t = new Trial(Scratch);
        t.World.InstallErrorAlways = "E: Could not get lock /var/lib/dpkg/lock-frontend. It is held by process 312 (unattended-upgr)";
        using var stop = new CancellationTokenSource();
        var said = new List<string>();
        var progress = new InlineProgress<SetupProgress>(p =>
        {
            if (p.Wait is not { } wait) return;
            said.Add(p.StepId + ": " + wait.Text);
            if (said.Count(w => w.Contains(SetupRunCopy.ForLock, StringComparison.Ordinal)) == 5) stop.Cancel();
        });
        var result = t.Executor().RunAsync("sess-1", _ => true, progress, stop.Token).WaitAsync(TimeSpan.FromSeconds(30)).GetAwaiter().GetResult();
        Equal(SetupRunOutcome.Cancelled, result.Outcome, Lines(result));
        Require(said.Any(w => w.StartsWith("of.install: " + SetupRunCopy.Waiting(SetupRunCopy.ForLock, 0)[..12], StringComparison.Ordinal)), string.Join("; ", said));
        // The two short calls that no Stop reaches keep theirs: writing setup's mark, and reading it before the removal at the end.
        Require(t.World.Limits.Count(l => l != Timeout.InfiniteTimeSpan) == 2, "where a person looks on, no other call has a limit: " + string.Join(",", t.World.Limits.Distinct()));
    }

    /// <summary>
    /// The loss Astra found: a person removes setup's Linux and makes their own, with the same name and in the same folder. An old record and
    /// the path prove nothing about what is there now, so setup neither removes it nor installs anything in it.
    /// </summary>
    private static void ReplacedInTheSameFolder()
    {
        using var t = new Trial(Scratch);
        Equal(SetupRunOutcome.Ready, t.Run().Outcome);
        t.World.ReplaceByHand(Scratch, sameFolder: true);
        string theirs = Path.Combine(t.Options.ImportFolder, "theirs.txt");
        Directory.CreateDirectory(t.Options.ImportFolder);
        File.WriteAllText(theirs, "work");
        var removal = t.Executor().RemoveAsync("sess-2").GetAwaiter().GetResult();
        Equal(0, t.World.Unregistered.Count, "their Linux is not unregistered: " + Lines(removal));
        Equal(true, File.Exists(theirs), "and nothing in its folder is deleted");
        Equal(StepOutcome.Refused, removal.Steps[0].Outcome);
        int calls = t.World.Calls.Count;
        var run = t.Run("sess-3");
        Equal("wsl.not-proven", run.Last!.CauseCode, Lines(run));
        Require(t.World.Calls.Skip(calls).All(c => !c.Contains(" install ", StringComparison.Ordinal) && !c.Contains("/usr/bin/install ", StringComparison.Ordinal)),
            "nothing is installed in it: " + string.Join("; ", t.World.Calls.Skip(calls)));
        Equal(0, t.World.Unregistered.Count);
    }

    private static void StoppedAfterTheMark()
    {
        using var t = new Trial(Scratch);
        t.World.StopAfter = "mark";
        var hung = t.Executor().RunAsync("sess-1", _ => true);
        Require(t.World.Stopped.Task.Wait(TimeSpan.FromSeconds(20)), "the stub reached its stop");
        Require(!hung.IsCompleted, "a killed process");
        string copy = Path.Combine(t.Root, "store-after-stop");
        Directory.CreateDirectory(copy);
        File.Copy(Path.Combine(t.Store.DirectoryPath, "setup-facts.jsonl"), Path.Combine(copy, "setup-facts.jsonl"));
        t.World.StopAfter = null;
        var resumed = new SetupExecutor(new SetupFactStore(copy), t.World, t.Options).RunAsync("sess-2", _ => true).GetAwaiter().GetResult();
        Equal(SetupRunOutcome.Ready, resumed.Outcome, Lines(resumed));
        Equal(1, t.World.Unregistered.Count, "the record held the mark before the import began, so the half-made Linux is setup's");
        var removal = new SetupExecutor(new SetupFactStore(copy), t.World, t.Options).RemoveAsync("sess-3").GetAwaiter().GetResult();
        Equal(StepOutcome.Succeeded, removal.Steps[0].Outcome, "and so is the one made after it: " + Lines(removal));
    }

    private static void OlderLinuxWithoutMark()
    {
        using var t = new Trial(Scratch);
        Equal(SetupRunOutcome.Ready, t.Run().Outcome);
        AsAnOlderAppLeftIt(t);
        int calls = t.World.Calls.Count;
        var again = t.Run("sess-2");
        Equal(SetupRunOutcome.Ready, again.Outcome, "it is used as before: " + Lines(again));
        Equal(SetupRunCopy.OlderLinux(Scratch), again.Steps.Single(s => s.StepId == "of.install").Message, "the person is told");
        NothingWritten(t, calls);
        var removal = t.Executor().RemoveAsync("sess-3").GetAwaiter().GetResult();
        Equal(StepOutcome.Refused, removal.Steps[0].Outcome);
        Equal(SetupRunCopy.OlderLinux(Scratch), removal.Steps[0].Message);
        Equal(0, t.World.Unregistered.Count);
    }

    /// <summary>No proof in the record and none in the Linux, as an older app left both.</summary>
    private static void AsAnOlderAppLeftIt(Trial t, string linux = Scratch)
    {
        string facts = t.Store.FilePath, text = File.ReadAllText(facts);
        string older = System.Text.RegularExpressions.Regex.Replace(text, "\"(mark|registration)\":\"[^\"]+\"", "\"$1\":null", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        Require(older != text, "positive control: the record held a proof");
        File.WriteAllText(facts, older);
        t.World.ForgetMark(linux);
    }

    private static void NothingWritten(Trial t, int since)
    {
        string[] reads = [.. SetupCommands.ReadOnlyRootCommands.Append(SetupCommands.ReadMark).Append(SetupCommands.ReadSourceList).Select(argv => " " + string.Join(' ', argv))];
        var written = t.World.Calls.Skip(since).Where(c => c.StartsWith("root ", StringComparison.Ordinal) && !reads.Any(r => c.EndsWith(r, StringComparison.Ordinal))).ToList();
        Require(written.Count == 0, "nothing is written into it: " + string.Join("; ", written));
        Equal(0, t.World.Unregistered.Count, "and it is not removed");
    }

    /// <summary>Astra's legacy case: an old successful import, and since then a person's own Linux in its place.</summary>
    private static void OldImportReplacedByHand()
    {
        using var t = new Trial(Scratch);
        Equal(SetupRunOutcome.Ready, t.Run().Outcome);
        AsAnOlderAppLeftIt(t);
        t.World.ReplaceByHand(Scratch, sameFolder: true);
        int calls = t.World.Calls.Count;
        var run = t.Run("sess-2");
        NothingWritten(t, calls);
        Equal("wsl.not-proven", run.Last!.CauseCode, Lines(run));
        Equal(SetupRunCopy.OlderLinux(Scratch), run.Last.Message);
    }

    /// <summary>Exported, removed by hand and imported again under the same name in the same folder: the mark came along, WSL's id did not.</summary>
    private static void CopyIsNeverSetups()
    {
        using var t = new Trial(Scratch);
        Equal(SetupRunOutcome.Ready, t.Run().Outcome);
        string? mark = t.World.MarkOf(Scratch);
        t.World.ReplaceByHand(Scratch, sameFolder: true, copy: true);
        Require(mark is not null && t.World.MarkOf(Scratch) == mark, "positive control: the copy holds setup's mark");
        var removal = t.Executor().RemoveAsync("sess-2").GetAwaiter().GetResult();
        Equal(0, t.World.Unregistered.Count, "a copy is the person's: " + Lines(removal));
        Equal("wsl.not-proven", removal.Steps[0].CauseCode);
        int calls = t.World.Calls.Count;
        var run = t.Run("sess-3");
        Equal("wsl.not-proven", run.Last!.CauseCode, Lines(run));
        NothingWritten(t, calls);
    }

    private static void ReplacedBetweenCommands()
    {
        // After the mark was read and before the removal: the last look is at WSL's id.
        using (var t = new Trial(Scratch))
        {
            Equal(SetupRunOutcome.Ready, t.Run().Outcome);
            // The first read of the mark finds out whether it is setup's; the second is the one right before the removal.
            t.World.AfterMarkRead = () => t.World.AfterMarkRead = () => t.World.ReplaceByHand(Scratch, sameFolder: true, copy: true);
            var removal = t.Executor().RemoveAsync("sess-2").GetAwaiter().GetResult();
            Equal(0, t.World.Unregistered.Count, "replaced before the removal: " + Lines(removal));
            Equal("wsl.not-proven", removal.Steps[0].CauseCode);
        }

        // After the import and the look at its id, before the mark is written.
        using (var t = new Trial(Scratch))
        {
            t.World.AfterRegistrationRead = () => t.World.ReplaceByHand(Scratch, sameFolder: true);
            var run = t.Run();
            Equal((string?)null, t.World.MarkOf(Scratch), "the replacement gets no mark of setup's");
            Equal("wsl.not-proven", run.Last!.CauseCode, Lines(run));
            Equal(0, t.World.Unregistered.Count, "nor is it removed after the failure");
        }

        // Before each later write.
        foreach (string step in new[] { "of.repo", "of.install" })
        {
            using var t = new Trial(Scratch);
            int calls = -1;
            var run = t.Executor().RunAsync("sess-1", s =>
            {
                if (s.Id == step)
                {
                    t.World.ReplaceByHand(Scratch, sameFolder: true, copy: true);
                    calls = t.World.Calls.Count;
                }
                return true;
            }).GetAwaiter().GetResult();
            NothingWritten(t, calls);
            Equal("wsl.not-proven", run.Last!.CauseCode, step + ": " + Lines(run));
        }
    }

    /// <summary>Ruling 450: between the end of the import and the first read of the id a replacement is not seen, so its length is recorded.</summary>
    private static void ImportRecordsTheUnreadTime()
    {
        using var t = new Trial(Scratch);
        t.World.RegistrationReadTakes = TimeSpan.FromMilliseconds(80);
        Equal(SetupRunOutcome.Ready, t.Run().Outcome);
        var steps = t.Store.ReadAll().Where(f => f.Step is not null).Select(f => f.Step!).ToList();
        var import = steps.Single(s => s.StepId == "wsl.base.import" && s.Outcome == StepOutcome.Succeeded);
        // A timer may end a little early; the upper end only tells it from the time of the whole step or run.
        Require(import.RegistrationReadMs is >= 60 && import.RegistrationReadMs <= import.DurationMs, $"the import's record holds the time: {import.RegistrationReadMs} of {import.DurationMs} ms");
        Require(steps.Any(s => s.StepId == "wsl.base.import" && s.Outcome == StepOutcome.Started && s.Registration is not null && s.RegistrationReadMs == import.RegistrationReadMs),
            "and holds it as soon as the id is known, also if the run is cut short after it");
        Require(steps.Where(s => s.StepId != "wsl.base.import").All(s => s.RegistrationReadMs is null), "no other step has one");

        using var broken = new Trial(Scratch);
        broken.World.RegistrationThrows = true;
        try { broken.Run(); }
        catch (IOException) { }
        Require(broken.Store.ReadAll().Any(f => f.Step is { StepId: "wsl.base.import", RegistrationReadMs: not null }), "recorded also when the read throws");
    }

    /// <summary>Astra's fourth read: the tests of the Linux that was there say nothing about the one of the same name that is there now.</summary>
    private static void ReplacedBetweenLooks()
    {
        const string Linux = RouteCatalogue.LegacyArm64WslDistroName;
        using var t = new Trial(RouteCatalogue.WslDistroName, Linux);
        t.World.PreInstall(Linux);
        Equal(SetupRunOutcome.Ready, t.Run().Outcome);
        int Tests() => t.World.Calls.Count(c => c.StartsWith("smoke ", StringComparison.Ordinal));
        var service = new SolverSetupService(t.Store.DirectoryPath, new StubProbe(t.World), setupActions: t.World, executorOptions: t.Options);
        bool Look()
        {
            service.RunSurveyAsync().GetAwaiter().GetResult();
            return service.Project(t.Route.Id, "sess-2").Screen == SetupScreenKind.Ready;
        }
        Equal(true, Look(), "positive control: the same Linux");
        Equal(1, Tests(), "and it is not tested again");

        t.World.ReplaceByHand(Linux, copy: true);
        Equal(true, Look(), "another one that works is Ready");
        Equal(2, Tests(), "after a test of its own");

        t.World.ReplaceByHand(Linux);
        Equal(false, Look(), "a broken one is not Ready on the test of the one before it");

        t.World.PreInstall(Linux);
        Equal(true, Look());
        t.World.RegistrationUnreadable = true;
        Equal(false, Look(), "an id that cannot be read confirms nothing");
        t.World.RegistrationUnreadable = false;
        Equal(true, Look(), "readable again");
    }

    /// <summary>Run All and the command line's run: the start in one Linux and the test in its replacement are not a test of either.</summary>
    private static void ReplacedBetweenStartAndTest()
    {
        const string Linux = RouteCatalogue.LegacyArm64WslDistroName;
        using var t = new Trial(RouteCatalogue.WslDistroName, Linux);
        t.World.PreInstall(Linux);
        var run = t.Executor().RunAsync("sess-1", s =>
        {
            if (s.Id == "smoke.openfoam") t.World.ReplaceByHand(Linux, copy: true);
            return true;
        }).GetAwaiter().GetResult();
        Require(t.World.Calls.Contains("identify " + Linux) && t.World.Calls.Contains("smoke " + Linux), "positive control: both ran");
        Require(run.Outcome != SetupRunOutcome.Ready, "Run All must not say Ready: " + Lines(run));
        Equal(StepOutcome.Failed, run.Last!.Outcome, Lines(run));
        Require(!t.Store.ReadAll().Any(f => f.Check is { Kind: BackendCheckKind.Smoke }), "the test of another registration is not kept");
        Require(!StepSelector.IsReady(t.Route, t.Store.ReadAll(), SetupExecutor.ReadingFrom(t.World)), "nor is it Ready from the record");
        Equal(SetupRunOutcome.Ready, t.Run("sess-2").Outcome, "the next run tests the one that is there");
    }

    /// <summary>The window's look, its survey and Run All on the same record, with what is there now in each of four states.</summary>
    private static void EveryReaderFourRegistrations()
    {
        const string Linux = RouteCatalogue.LegacyArm64WslDistroName;
        Trial Tested(string what)
        {
            var t = new Trial(RouteCatalogue.WslDistroName, Linux);
            t.World.PreInstall(Linux);
            Equal(SetupRunOutcome.Ready, t.Run().Outcome);
            if (what == "another") t.World.ReplaceByHand(Linux, copy: true);
            if (what == "no id in the record") AsAnOlderAppLeftIt(t, Linux);
            if (what == "unreadable") t.World.RegistrationUnreadable = t.World.RegistrationThrows = true;
            return t;
        }
        int Tests(Trial t) => t.World.Calls.Count(c => c.StartsWith("smoke ", StringComparison.Ordinal));
        SolverSetupService Service(Trial t) => new(t.Store.DirectoryPath, new StubProbe(t.World), setupActions: t.World, executorOptions: t.Options);
        bool Ready(Trial t) => Service(t).Project(t.Route.Id, "sess-2").StatusSummary.Readiness == SolverReadiness.Ready;
        foreach (string what in new[] { "same", "another", "no id in the record", "unreadable" })
        {
            using (var t = Tested(what))
                Equal(what == "same", Ready(t), what + ": at the window's start and on its start buttons");
            using (var t = Tested(what))
            {
                int before = Tests(t);
                Service(t).RunSurveyAsync().GetAwaiter().GetResult();
                Equal(what is "another" or "no id in the record" ? before + 1 : before, Tests(t), what + ": the survey tests only what has to be");
                Equal(what != "unreadable", Ready(t), what + ": after the survey");
            }
            using (var t = Tested(what))
            {
                if (what == "unreadable") t.World.RegistrationThrows = false;
                int before = Tests(t);
                var outcome = t.Run("sess-3").Outcome;
                Equal(what != "unreadable", outcome == SetupRunOutcome.Ready, what + ": Run All says " + outcome);
                Require(what == "same" ? Tests(t) == before : what == "unreadable" || Tests(t) == before + 1, what + ": tests in Run All " + (Tests(t) - before));
            }
        }
    }

    private static void MarkCannotBeRead()
    {
        using var t = new Trial(Scratch);
        Equal(SetupRunOutcome.Ready, t.Run().Outcome);
        t.World.MarkUnreadable = true;
        int calls = t.World.Calls.Count;
        var removal = t.Executor().RemoveAsync("sess-2").GetAwaiter().GetResult();
        Equal("wsl.mark-unreadable", removal.Steps[0].CauseCode, Lines(removal));
        Equal(SetupRunCopy.MarkUnreadable(Scratch), removal.Steps[0].Message);
        var run = t.Run("sess-3");
        Equal("wsl.mark-unreadable", run.Last!.CauseCode, Lines(run));
        Require(!RouteCatalogue.GetCause("wsl.mark-unreadable").Summary.Contains("did not make", StringComparison.Ordinal), "it does not claim that setup did not make it");
        NothingWritten(t, calls);
        t.World.MarkUnreadable = false;
        Equal(StepOutcome.Succeeded, t.Executor().RemoveAsync("sess-4").GetAwaiter().GetResult().Steps[0].Outcome, "readable again, and it is setup's");
    }

    /// <summary>The real actions, over a scripted runner and with a name that no Linux on this computer has: nothing starts.</summary>
    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private static void RealRemovalNeedsTheRegistration()
    {
        string dir = NewRoot(), name = SetupExecutorOptions.ScratchPrefix + Guid.NewGuid().ToString("N");
        try
        {
            int started = 0;
            var runner = new ScriptedRunner(_ => { started++; return new ProcessRunResult(0, "", "", false, false, 0); });
            var actions = new WindowsSetupActions(new SetupExecutorOptions(dir, name), new StubProbe(new SetupStubWorld()), runner);
            var read = System.Diagnostics.Stopwatch.StartNew();
            var found = actions.RegistrationAsync(name, CancellationToken.None).GetAwaiter().GetResult();
            Console.WriteLine($"MEASURE registration read {read.Elapsed.TotalMilliseconds:F2} ms");
            Require(found is null, "no Linux has this name");
            var removal = actions.UnregisterAsync(name, Guid.NewGuid().ToString("B"), TimeSpan.FromSeconds(5), CancellationToken.None).GetAwaiter().GetResult();
            Equal("wsl.not-proven", removal.CauseCode);
            Equal(0, started, "no removal is started");
        }
        finally { TryDelete(dir); }
    }

    private static void ForeignFilesStay()
    {
        using var t = new Trial(Scratch);
        Equal(SetupRunOutcome.Ready, t.Run().Outcome);
        string other = Path.Combine(t.Options.ImportFolder, "notes", "mine.txt");
        Directory.CreateDirectory(Path.GetDirectoryName(other)!);
        File.WriteAllText(other, "work");
        var removal = t.Executor().RemoveAsync("sess-2").GetAwaiter().GetResult();
        Equal(StepOutcome.Succeeded, removal.Steps[0].Outcome, Lines(removal));
        Equal(1, t.World.Unregistered.Count, "setup's own Linux goes");
        Equal(true, File.Exists(other), "a file that setup did not make stays");
    }

    private static void StopBeforeEveryStep()
    {
        foreach (string next in new[] { "wsl.base.download", "wsl.base.import", "of.repo", "of.install", "of.identify", "smoke.openfoam" })
        {
            using var t = new Trial(Scratch);
            using var stop = new CancellationTokenSource();
            int before = -1;
            var result = t.Executor().RunAsync("sess-1", step =>
            {
                if (step.Id == next)
                {
                    before = t.World.Calls.Count;
                    stop.Cancel();
                }
                return true;
            }, cancellationToken: stop.Token).GetAwaiter().GetResult();
            Equal(SetupRunOutcome.Cancelled, result.Outcome, next + ": " + Lines(result));
            // What follows is only the removal of what this run made.
            Require(t.World.Calls.Skip(before).All(c => c.StartsWith("unregister ", StringComparison.Ordinal) || c.Contains("/usr/bin/cat ", StringComparison.Ordinal)),
                $"{next} was stopped before it began: {string.Join("; ", t.World.Calls.Skip(before))}");
        }
    }

    private static void WatchedRemoval()
    {
        using var t = new Trial(Scratch);
        Equal(SetupRunOutcome.Ready, t.Run().Outcome);
        t.World.UnregisterGate = new TaskCompletionSource();
        var said = new List<string>();
        var progress = new InlineProgress<SetupProgress>(p =>
        {
            if (p.Wait is not { } wait) return;
            said.Add(wait.Text);
            Equal(false, wait.CanStop, "no Stop that would do nothing");
            if (said.Count == 3) t.World.UnregisterGate.TrySetResult();
        });
        var removal = t.Executor().RemoveAsync("sess-2", progress).WaitAsync(TimeSpan.FromSeconds(30)).GetAwaiter().GetResult();
        Equal(SetupRunOutcome.Removed, removal.Outcome, Lines(removal));
        Equal(Timeout.InfiniteTimeSpan, t.World.Limits[^1], "no clock ends it while a person looks on");
        Require(said.Count >= 3 && said.All(w => w.Contains("cannot be stopped", StringComparison.Ordinal) && !w.Contains("Stop ends it", StringComparison.Ordinal)), string.Join("; ", said));
    }

    private static void IndexNotReached()
    {
        using var t = new Trial(Scratch);
        t.World.UpdateOnlyWarns = true;
        var result = t.Run();
        Equal("of.repo", result.Last!.StepId, Lines(result));
        Equal("apt.unreachable", result.Last.CauseCode);
        t.World.UpdateOnlyWarns = false;
        Equal(SetupRunOutcome.Ready, t.Run("sess-2").Outcome);
    }

    private static void KeptImageLittleDisk()
    {
        using var t = new Trial(Scratch);
        Equal(SetupRunOutcome.Paused, t.Executor().RunAsync("sess-1", step => step.Id != "wsl.base.import").GetAwaiter().GetResult().Outcome);
        // What the image already takes is not asked for again.
        t.World.Free = t.Route.RequiredDiskBytes - t.ImagePin.SizeBytes - 1;
        var result = t.Run("sess-2");
        Equal("disk.low", result.Last!.CauseCode, Lines(result));
        Equal("wsl.base.import", result.Last.StepId);
        Equal(0, t.World.DistroNames().Count);
        t.World.Free = t.Route.RequiredDiskBytes - t.ImagePin.SizeBytes;
        Equal(SetupRunOutcome.Ready, t.Run("sess-3").Outcome);
    }

    private static void VirtualMachineServiceAbsent()
    {
        using var t = new Trial(Scratch);
        t.World.VirtualMachineService = false;
        var first = t.Run();
        Equal("wsl.enable", first.Last!.StepId, Lines(first));
        Equal(1, t.World.Calls.Count, "only the prompt: " + string.Join(",", t.World.Calls));
        t.World.VirtualMachineService = true;
        t.World.RestartWindows();
        Equal(SetupRunOutcome.Ready, t.Run("sess-2").Outcome);
    }

    /// <summary>
    /// UNCALLED-WRITER control (defect-classes.md; recurred as FR-113): every catalogue step of a route the app runs has an executor
    /// path, and the executor has no path for a step the catalogue lacks. A route the app does not run is named here with its reason,
    /// so a new route or step fails this check until it gets a path or a named reason. Every public adapter has a caller in src.
    /// </summary>
    private static void EveryStepHasAnExecutorPath()
    {
        var notRun = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [RouteCatalogue.WinSu2Id] = "no SU2 smoke runner in the product yet; the window says the app does not run this route",
        };
        var missing = new List<string>();
        foreach (var route in RouteCatalogue.AllRoutes)
        {
            bool run = SetupExecutor.RoutesRun.Contains(route.Id);
            Require(run != notRun.ContainsKey(route.Id), $"{route.Id} is either run by the app or named with a reason, not both or neither");
            if (!run) continue;
            foreach (string id in route.Steps.Select(s => s.Id).Concat(route.UndoStepIds))
                if (!SetupExecutor.HasExecutorPath(route.Id, id)) missing.Add(route.Id + "/" + id);
            foreach (string id in SetupExecutor.StepIdsRun)
                Require(route.Steps.Any(s => s.Id == id), $"the executor runs '{id}', which {route.Id} does not have");
        }
        Require(missing.Count == 0, "catalogue steps with no executor path: " + string.Join(", ", missing));

        // Every public adapter is called from product code outside its own file (UnpackAndVerifySu2 waits on the SU2 route above).
        string src = Path.Combine(StripFixtureTests.RepoRoot(), "src");
        string adapters = Path.Combine(src, "CfdWorkbench.Analysis", "SolverSetup", "WindowsSetupAdapters.cs");
        string[] callers = Directory.EnumerateFiles(src, "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal) &&
                        !string.Equals(Path.GetFullPath(f), Path.GetFullPath(adapters), StringComparison.OrdinalIgnoreCase))
            .Select(File.ReadAllText).ToArray();
        var uncalled = typeof(WindowsSetupAdapters).GetMethods(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly)
            .Select(m => m.Name).Distinct()
            .Where(name => name != nameof(WindowsSetupAdapters.UnpackAndVerifySu2))
            .Where(name => !callers.Any(text => text.Contains(name + "(", StringComparison.Ordinal)))
            .ToList();
        Require(uncalled.Count == 0, "adapters with no caller in src: " + string.Join(", ", uncalled));
    }

    private static void TypedCommandsAndKey()
    {
        var route = RouteCatalogue.GetRoute(RouteCatalogue.WinWslOpenFoamId);
        string Shown(string id) => route.Steps.Single(s => s.Id == id).TechnicalCommand;
        Require(Shown("of.repo").Contains("-u root -e " + string.Join(' ', SetupCommands.AptGetUpdate), StringComparison.Ordinal), Shown("of.repo"));
        Require(Shown("of.repo").Contains(SetupCommands.SourceListPath, StringComparison.Ordinal), Shown("of.repo"));
        Require(Shown("of.install").EndsWith("-u root -e " + string.Join(' ', SetupCommands.AptGetInstall), StringComparison.Ordinal), Shown("of.install"));
        Require(Shown("wsl.enable").StartsWith("wsl.exe " + string.Join(' ', SetupCommands.WslEnableArguments), StringComparison.Ordinal), Shown("wsl.enable"));
        Equal("deb [arch=arm64 signed-by=/etc/apt/keyrings/openfoam-archive-keyring.gpg] https://dl.openfoam.com/repos/deb noble main",
            SetupCommands.SourceLine(SetupArch.Arm64));
        Equal("amd64", SetupCommands.DebArch(SetupArch.X64));
        foreach (var pin in route.Pins)
            Require(pin.Url.StartsWith("https://", StringComparison.Ordinal), "every pin is HTTPS: " + pin.Url);

        // The signing key as fetched from https://dl.openfoam.com/pubkey.gpg on 2026-12-16 (docs/proof/setup-executor): its primary
        // key's fingerprint is the pinned one, read without a tool; one changed byte in the key changes it.
        byte[] key = File.ReadAllBytes(Path.Combine(StripFixtureTests.RepoRoot(), "tests", "CfdWorkbench.Analysis.Tests", "Fixtures", "setup", "openfoam-pubkey.asc"));
        Equal(RouteCatalogue.OpenFoamGpgFingerprint, OpenPgpKey.PrimaryFingerprint(key));
        byte[] ring = OpenPgpKey.Dearmor(key);
        Equal(0x99, ring[0] & 0xFF, "the binary ring starts with an old-format public key packet");
        byte[] tampered = (byte[])ring.Clone();
        tampered[20] ^= 0x01;
        Require(OpenPgpKey.PrimaryFingerprint(tampered) != RouteCatalogue.OpenFoamGpgFingerprint, "a changed key has another fingerprint");
        bool refused = false;
        try { OpenPgpKey.PrimaryFingerprint(Encoding.ASCII.GetBytes("not a key")); }
        catch (FormatException) { refused = true; }
        Require(refused, "anything else is refused");

        Equal(63_200_000L, SetupExecutor.FetchedBytes("Fetched 63.2 MB in 9s (7,012 kB/s)"));
        Equal(1_285_000L, SetupExecutor.FetchedBytes("Fetched 1,285 kB in 2s (642 kB/s)"));
        Equal(0L, SetupExecutor.FetchedBytes("nothing fetched"));
        foreach (string line in SetupRunCopy.All())
            Require(SetupCopyLint.Lint(line).Passed, "SETUP-04: no command to type in '" + line + "'");
    }

    /// <summary>
    /// Security lens, blocker 1: a <c>signed-by</c> keyring trusts every key in it, so an answer with the real key followed by a second
    /// key (a TLS-inspecting proxy, a mirror) must be refused before anything is written into the distro; so must any packet setup
    /// does not write, and any ring whose SHA-256 is not the pinned one.
    /// </summary>
    private static void SecondKeyRefused()
    {
        byte[] ring = OpenPgpKey.Dearmor(SetupStubWorld.SigningKey());
        Equal(RouteCatalogue.OpenFoamKeyringSha256, Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(ring)).ToLowerInvariant(),
            "the pinned keyring is the fetched key, dearmored");
        byte[] second = (byte[])ring.Clone();
        second[40] ^= 0x01;                                    // another key: same shape, other key material
        byte[] twoKeys = [.. ring, .. second];
        byte[] withSubkey = [.. ring, 0x80 | (14 << 2) | 1, .. ring[1..528]];   // the primary key packet again, re-tagged as a subkey (tag 14)
        foreach (var (what, answer) in new[] { ("a second key", twoKeys), ("a subkey packet", withSubkey) })
        {
            using var t = new Trial(Scratch);
            t.World.Key = answer;
            var result = t.Run();
            Equal(SetupRunOutcome.Stopped, result.Outcome, what + ": " + Lines(result));
            Equal("of.repo", result.Last!.StepId, what);
            Equal(SetupRunCopy.KeyMismatch, result.Last.Message.Split(SetupRunCopy.RemovedByRun(Scratch))[0].TrimEnd(), what);
            Require(!t.World.Calls.Any(c => c.Contains(SetupCommands.KeyringPath, StringComparison.Ordinal) || c.EndsWith(string.Join(' ', SetupCommands.AptGetUpdate), StringComparison.Ordinal)),
                what + ": nothing written into the distro: " + string.Join(" | ", t.World.Calls));
        }
    }

    /// <summary>
    /// Security lens, blocker 2: a name taken after step 1's survey (by hand during the download, or in the moment before WSL imports)
    /// is refused, and so is a distro setup made that someone replaced by hand; setup unregisters none of them. Ownership is WSL's
    /// own record of where the distro's disk is, never the facts alone.
    /// </summary>
    private static void NameTakenLaterNeverUnregistered()
    {
        foreach (string when in new[] { "during the download", "at the import" })
        {
            using var t = new Trial(Scratch);
            if (when == "during the download") t.World.TakeNameDuringDownload = Scratch;
            else t.World.TakeNameAtImport = true;
            var result = t.Run();
            Equal(SetupRunOutcome.Stopped, result.Outcome, when + ": " + Lines(result));
            Equal("wsl.base.import", result.Last!.StepId, when);
            Equal(StepOutcome.Refused, result.Last.Outcome, when);
            Equal("wsl.name-taken", result.Last.CauseCode, when);
            Equal(SetupRunCopy.NameTaken(Scratch), result.Last.Message, when);
            Equal(0, t.World.Unregistered.Count, when + ": never unregistered");
            Equal(Scratch, string.Join(",", t.World.DistroNames()), when + ": the other one's distro stays");
            Equal(0, result.RemovedByCleanup.Count, when);
        }

        using (var t = new Trial(Scratch))
        {
            Equal(SetupRunOutcome.Ready, t.Run().Outcome);
            t.World.ReplaceByHand(Scratch);
            var removal = t.Executor().RemoveAsync("sess-2").GetAwaiter().GetResult();
            Equal(StepOutcome.Refused, removal.Steps[0].Outcome, "a replaced distro is not setup's: " + removal.Steps[0].Message);
            Equal(SetupRunCopy.NotMadeBySetup(Scratch), removal.Steps[0].Message);
            var again = t.Run("sess-3");
            Equal(StepOutcome.Refused, again.Last!.Outcome, Lines(again));
            Equal("wsl.name-taken", again.Last.CauseCode);
            Equal(0, t.World.Unregistered.Count, "never unregistered");
        }

        Equal("wsl.name-taken", WindowsSetupAdapters.ClassifyWindowsFailure("wsl.base.import", -1,
            "A distribution with the supplied name already exists.\nError code: Wsl/Service/RegisterDistro/ERROR_ALREADY_EXISTS"));
        Equal("wsl.name-taken", WindowsSetupAdapters.ClassifyWindowsFailure("wsl.base.import", -1, "Error: 0x800700b7"));
        Require(SetupExecutor.SamePath(@"\\?\C:\AppRoot\CFD Workbench\wsl\cfdw-openfoam2512\", @"C:\AppRoot\CFD Workbench\wsl\cfdw-openfoam2512"),
            @"BasePath with the \\?\ prefix and a trailing separator is the same folder");
        Require(!SetupExecutor.SamePath(null, @"C:\a") && !SetupExecutor.SamePath(@"C:\b", @"C:\a"), "anything else is not");
    }

    /// <summary>
    /// Security lens, major: the one elevated program is started by its full path in System32, from System32, so a wsl.exe planted
    /// in the current folder or a user-writable PATH folder is never the one Windows elevates. Nothing is started here.
    /// </summary>
    private static void ElevatedStartByFullPath()
    {
        var psi = WindowsSetupAdapters.ElevatedWslStartInfo();
        string system = Environment.GetFolderPath(Environment.SpecialFolder.System);
        Require(Path.IsPathFullyQualified(psi.FileName), "a full path: " + psi.FileName);
        Equal(Path.Combine(system, "wsl.exe"), psi.FileName, "System32's wsl.exe");
        Equal(system, psi.WorkingDirectory, "started from System32");
        Equal("runas", psi.Verb);
        Equal(string.Join(' ', SetupCommands.WslEnableArguments), psi.Arguments);
    }

    /// <summary>Security lens, minor 1: from the image's hash check through the import, nothing can change the checked file.</summary>
    private static void ImageHeldThroughImport()
    {
        using var t = new Trial(Scratch);
        t.World.TamperAtImport = true;
        var result = t.Run();
        Equal(SetupRunOutcome.Ready, result.Outcome, Lines(result));
        Equal(true, t.World.TamperBlocked, "a write to the checked image during the import is refused");
    }

    /// <summary>Security lens, minor 2: openfoam2512-common's index hash is pinned as openfoam2512's is; a changed one stops the install.</summary>
    private static void CommonPackagePinned()
    {
        using var t = new Trial(Scratch);
        t.World.CommonSha = new string('0', 64);
        var result = t.Run();
        Equal(SetupRunOutcome.Stopped, result.Outcome, Lines(result));
        Equal("of.install", result.Last!.StepId);
        Equal("download.hash-mismatch", result.Last.CauseCode, result.Last.Message);
        Require(!t.World.Calls.Any(c => c.EndsWith(string.Join(' ', SetupCommands.AptGetInstall), StringComparison.Ordinal)), "nothing installed");
    }

    /// <summary>Security lens, minor 3: facts, reports and the console's JSON name the pinned file, never a local path with the user's name.</summary>
    private static void NoLocalPathInFacts()
    {
        using var t = new Trial(Scratch);
        var result = t.Run();
        Equal(SetupRunOutcome.Ready, result.Outcome, Lines(result));
        var removal = t.Executor().RemoveAsync("sess-2").GetAwaiter().GetResult();
        foreach (var r in result.Steps.Concat(removal.Steps))
            Require(!(r.Target ?? "").Contains(t.Root, StringComparison.OrdinalIgnoreCase) && !r.Message.Contains(t.Root, StringComparison.OrdinalIgnoreCase),
                $"{r.StepId}: no local path ({r.Target}; {r.Message})");
        foreach (var f in t.Store.ReadAll().Where(f => f.Step is not null).Select(f => f.Step!))
            Require(!(f.Target ?? "").Contains(t.Root, StringComparison.OrdinalIgnoreCase) && !(f.Message ?? "").Contains(t.Root, StringComparison.OrdinalIgnoreCase),
                $"{f.StepId}: no local path in the fact ({f.Target}; {f.Message})");
    }

    /// <summary>
    /// Ruling 346 D4: the read-only package check reads a hand-installed distro against the pins, runs only the three read-only
    /// commands, and writes no fact. A changed common-package hash reads as a mismatch of that package only.
    /// </summary>
    private static void PackageCheckReadOnly()
    {
        using var t = new Trial(Scratch);
        var ready = t.Run();
        Equal(SetupRunOutcome.Ready, ready.Outcome, Lines(ready));
        int facts = t.Store.ReadAll().Count;
        t.World.Calls.Clear();
        var check = t.Executor().CheckPackagesAsync(t.Options.DistroName, SetupArch.Arm64).GetAwaiter().GetResult();
        Require(check.Matches && check.Installed && check.MainMatchesPin && check.CommonMatchesPin && check.IndexArch == "arm64",
            $"the pinned packages match: {check}");
        string[] readOnly = [string.Join(' ', SetupCommands.InstalledQuery), string.Join(' ', SetupCommands.IndexEntry), string.Join(' ', SetupCommands.CommonIndexEntry)];
        Require(t.World.Calls.Count == 3 && t.World.Calls.All(c => readOnly.Any(r => c.EndsWith(r, StringComparison.Ordinal))),
            "only the three read-only commands: " + string.Join(" | ", t.World.Calls));
        Equal(facts, t.Store.ReadAll().Count, "no fact written");
        t.World.CommonSha = new string('0', 64);
        var changed = t.Executor().CheckPackagesAsync(t.Options.DistroName, SetupArch.Arm64).GetAwaiter().GetResult();
        Require(!changed.Matches && changed.MainMatchesPin && !changed.CommonMatchesPin, $"a changed common hash is a mismatch of that package: {changed}");
    }

    /// <summary>
    /// The real actions run only the read-only root commands in a distro setup did not make (the hand-installed one), whatever the
    /// executor asks. Over a scripted runner: nothing starts.
    /// </summary>
    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private static void OtherDistroReadOnly()
    {
        string dir = NewRoot();
        try
        {
            var started = new List<string>();
            var runner = new ScriptedRunner(r => { started.Add(string.Join(' ', r.Arguments)); return new ProcessRunResult(0, "", "", false, false, 0); });
            var actions = new WindowsSetupActions(new SetupExecutorOptions(dir, SetupExecutorOptions.ScratchPrefix + "mine"), new StubProbe(new SetupStubWorld()), runner);
            var refused = Catch(() => actions.RunAsRootAsync("cfdw-not-mine", SetupCommands.AptGetInstall, TimeSpan.FromSeconds(5), CancellationToken.None).GetAwaiter().GetResult());
            Require(refused is Core.ContractError && started.Count == 0, $"an install in a distro setup did not make is refused before it starts ({refused?.GetType().Name}): {string.Join(" | ", started)}");
            foreach (var argv in SetupCommands.ReadOnlyRootCommands)
                actions.RunAsRootAsync("cfdw-not-mine", argv, TimeSpan.FromSeconds(5), CancellationToken.None).GetAwaiter().GetResult();
            Equal(SetupCommands.ReadOnlyRootCommands.Count, started.Count, "the read-only commands run there");
            actions.RunAsRootAsync(SetupExecutorOptions.ScratchPrefix + "mine", SetupCommands.AptGetInstall, TimeSpan.FromSeconds(5), CancellationToken.None).GetAwaiter().GetResult();
            Equal(SetupCommands.ReadOnlyRootCommands.Count + 1, started.Count, "setup's own distro takes the install");
        }
        finally
        {
            try { Directory.Delete(dir, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }

    private static Exception? Catch(Action action)
    {
        try { action(); return null; }
        catch (Exception e) { return e; }
    }

    private sealed class ScriptedRunner(Func<ProcessRunRequest, ProcessRunResult> handler) : IProcessRunner
    {
        public Task<ProcessRunResult> RunAsync(ProcessRunRequest request, CancellationToken cancellationToken) => Task.FromResult(handler(request));
    }

    private static void ServiceForACheckHasNoRealActions()
    {
        string dir = NewRoot();
        try
        {
            var service = new SolverSetupService(dir, new StubProbe(new SetupStubWorld()));
            Equal<SetupExecutor?>(null, service.Executor, "a service built with its own store acts only through actions it is given");
            var stubbed = new SolverSetupService(dir, new StubProbe(new SetupStubWorld()), setupActions: new SetupStubWorld(),
                executorOptions: new SetupExecutorOptions(dir, Scratch));
            Require(stubbed.Executor is not null, "given actions, it has an executor");
            bool refused = false;
            try { new SetupExecutorOptions(dir, "Ubuntu-24.04").Validate(); }
            catch (Core.ContractError e) when (e.Code == "SETUP-DISTRO-NAME") { refused = true; }
            Require(refused, "setup makes only its own name or a scratch name");
        }
        finally { TryDelete(dir); }
    }

    // ---- the stub computer ----------------------------------------------------------------------------------------------------

    internal static string NewRoot()
    {
        // A space in the root, as in the product's "CFD Workbench" folder (TOOL-NAME-RULE).
        string dir = Path.Combine(Path.GetTempPath(), "cfdw setup-exec-" + Guid.NewGuid().ToString("N")[..10]);
        Directory.CreateDirectory(dir);
        return dir;
    }

    private static void TryDelete(string dir)
    {
        try { if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    private static string Lines(SetupRunResult r) =>
        r.Outcome + "\n" + string.Join("\n", r.Steps.Select(s => $"  {s.StepNumber} {s.StepId} {s.Outcome} {s.CauseCode} {s.Message}"));

    private static void Require(bool condition, string what)
    {
        if (!condition) throw new InvalidOperationException(what);
    }

    private sealed class Trial : IDisposable
    {
        public Trial(string target, params string[] existing)
        {
            Root = NewRoot();
            Options = new SetupExecutorOptions(Root, target)
            {
                Pace = new SetupPace(TimeSpan.FromMilliseconds(20), TimeSpan.FromMilliseconds(5), TimeSpan.FromMilliseconds(5), TimeSpan.FromSeconds(5))
            };
            Store = new SetupFactStore(Path.Combine(Root, "solver-setup"));
            World = new SetupStubWorld();
            foreach (string name in existing) World.AddDistro(name);
            Route = RouteCatalogue.GetRoute(RouteCatalogue.WinWslOpenFoamId);
            ImagePin = RouteCatalogue.PinsFor(Route, SetupArch.Arm64).Single(p => p.FileName.EndsWith(".wsl", StringComparison.Ordinal));
        }

        public string Root { get; }
        public SetupExecutorOptions Options { get; }
        public SetupFactStore Store { get; }
        public SetupStubWorld World { get; }
        public RouteDefinition Route { get; }
        public RoutePin ImagePin { get; }
        public string CachedImage => Path.Combine(Options.CacheFolder, ImagePin.FileName);

        public SetupExecutor Executor() => new(Store, World, Options);

        public SetupRunResult Run(string session = "sess-1") => Executor().RunAsync(session, _ => true).GetAwaiter().GetResult();

        public void Dispose() => TryDelete(Root);
    }

    private sealed class StubProbe(SetupStubWorld world) : IHostSurveyProbe
    {
        public Task<HostSurveyFact> SurveyAsync(CancellationToken cancellationToken, IProgress<SetupWait?>? watcher = null) => Task.FromResult(world.Survey());
    }
}
