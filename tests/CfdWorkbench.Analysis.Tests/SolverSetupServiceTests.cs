using CfdWorkbench.Analysis;
using CfdWorkbench.Analysis.SolverSetup;
using CfdWorkbench.Core.SolverSetup;
using CfdWorkbench.Tests.Shared;
using static CfdWorkbench.Analysis.Tests.AnalysisChecks;

namespace CfdWorkbench.Analysis.Tests;

/// <summary>
/// SetupFactStore (append-only JSONL, read/write sharing, interrupted recovery),
/// SolverSetupService orchestration, SolverSetupProjection (UI-ready view models for Wave 8C),
/// and Labels.Solver* SETUP-04 copy lint compliance.
/// </summary>
internal static class SolverSetupServiceTests
{
    internal static void Run()
    {
        Check("SolverSetup_FactStore_AppendReadAndInterruptedRecovery", FactStoreAppendAndRecovery);
        Check("SolverSetup_FactStore_Reader_OpenWhileWriterHeld", FactStoreReaderWhileWriterHeld);
        Check("SolverSetup_FactStore_Writer_OpenWhileReaderHeld", FactStoreWriterWhileReaderHeld);
        Check("SolverSetup_FactStore_ReadAll_TrailingUnterminatedLineIsNotAFact", FactStoreTrailingUnterminatedLine);
        Check("SolverSetup_FactStore_ReadAll_DamagedMiddleLineIsSkipped", FactStoreDamagedMiddleLine);
        Check("SolverSetup_FactStore_Append_WriterReleasedAfter200ms", FactStoreWriterReleased);
        Check("SolverSetup_FactStore_Append_WriterHeldReturnsNotesError", FactStoreWriterHeld);
        Check("SolverSetup_Service_FlowProjectionAndLabelsLint", ServiceFlowAndProjection);
        Check("SolverSetup_LicenceMustBeShown_BeforeProjectionCanStartOrConsentAccepted", LicenceMustBeShownBeforeAccept);
        Check("SolverSetup_ExistingQualifiedWslDistro_IgnoresUnrelatedRebootPending_AndAutoVerifiesReadOnly", ExistingQualifiedWslDistroAutoVerifiesReadOnly);
    }

    private static void FactStoreAppendAndRecovery()
    {
        string dir = Path.Combine(Path.GetTempPath(), "cfdw-factstore-" + Guid.NewGuid().ToString("N"));
        try
        {
            var store = new SetupFactStore(dir);
            var t0 = DateTimeOffset.Parse("2026-11-23T12:00:00Z");
            var route = RouteCatalogue.GetRoute(RouteCatalogue.WinWslOpenFoamId);

            var survey = new HostSurveyFact("s1", t0, SetupOs.Windows, "Windows 11", 26100, SetupArch.X64,
                150_000_000_000L, false, true, true, false, null, [], [], "Dell", false, false, 95);
            store.Append(SetupFactEnvelope.ForSurvey(survey));
            store.Append(SetupFactEnvelope.ForStep(new EnvironmentStepFact(
                "st-open", "sess-1", route.Id, route.Version, "wsl.enable", "c-1",
                t0.AddSeconds(1), null, StepOutcome.Started, null, null, true, 0, null, null)));

            // Concurrent read while file exists succeeds cleanly (FileShare.ReadWrite | FileShare.Delete).
            var raw = store.ReadAll();
            Equal(2, raw.Count);

            // Recovery closes the open attempt as Interrupted.
            var recovered = store.RecoverInterruptedOnLaunch(t0.AddMinutes(1));
            Equal(3, recovered.Count);
            Equal(StepOutcome.Interrupted, recovered[2].Step!.Outcome);

            // Re-running recovery is idempotent (no second Interrupted written).
            var recoveredAgain = store.RecoverInterruptedOnLaunch(t0.AddMinutes(2));
            Equal(3, recoveredAgain.Count);
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }

    private static void FactStoreReaderWhileWriterHeld() => InFactStore(store =>
    {
        store.Append(SurveyFact("first"));
        using var writer = new FileStream(store.FilePath, FileMode.Append, FileAccess.Write, FileShare.Read | FileShare.Delete);
        writer.Write("{\"kind\":"u8);
        writer.Flush(flushToDisk: true);
        Equal("first", store.ReadAll().Single().Survey!.FactId);
    });

    private static void FactStoreWriterWhileReaderHeld() => InFactStore(store =>
    {
        store.Append(SurveyFact("first"));
        using var reader = store.OpenRead();
        store.Append(SurveyFact("second"));
        Equal(2, store.ReadAll().Count);
    });

    private static void FactStoreTrailingUnterminatedLine() => InFactStore(store =>
    {
        store.Append(SurveyFact("first"));
        string last = System.Text.Json.JsonSerializer.Serialize(SurveyFact("unfinished"), new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web));
        File.AppendAllText(store.FilePath, last[..^2]);
        Equal("first", store.ReadAll().Single().Survey!.FactId);
        File.AppendAllText(store.FilePath, last[^2..]);
        Equal("first", store.ReadAll().Single().Survey!.FactId);
        File.AppendAllText(store.FilePath, "\n");
        Equal(2, store.ReadAll().Count);
    });

    private static void FactStoreDamagedMiddleLine() => InFactStore(store =>
    {
        store.Append(SurveyFact("first"));
        using var reader = store.OpenRead();
        File.AppendAllText(store.FilePath, "not json\n");
        store.Append(SurveyFact("after"));
        Equal("first,after", string.Join(',', store.ReadAll().Select(f => f.Survey!.FactId)));
    });

    private static void FactStoreWriterReleased() => InFactStore(store =>
    {
        store.Append(SurveyFact("first"));
        using var holder = new FileStream(store.FilePath, FileMode.Append, FileAccess.Write, FileShare.Read | FileShare.Delete);
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var task = Task.Run(() => { started.SetResult(); store.Append(SurveyFact("second")); });
        Require(started.Task.Wait(TimeSpan.FromSeconds(5)), "the production writer did not start");
        Require(!task.Wait(TimeSpan.FromMilliseconds(200)), "the production writer must still be held after 200 ms");
        holder.Dispose();
        task.GetAwaiter().GetResult();
        Equal(2, store.ReadAll().Count);
    });

    private static void FactStoreWriterHeld() => InFactStore(store =>
    {
        store.Append(SurveyFact("first"));
        using var holder = new FileStream(store.FilePath, FileMode.Append, FileAccess.Write, FileShare.Read | FileShare.Delete);
        var started = new TaskCompletionSource<System.Diagnostics.Stopwatch>(TaskCreationOptions.RunContinuationsAsynchronously);
        var task = Task.Run(() => { started.SetResult(System.Diagnostics.Stopwatch.StartNew()); store.Append(SurveyFact("second")); });
        Require(started.Task.Wait(TimeSpan.FromSeconds(5)), "the production writer did not start");
        try { task.GetAwaiter().GetResult(); throw new InvalidOperationException("held writer did not fail"); }
        catch (SetupNotesException e)
        {
            Equal(32, (e.InnerException?.HResult ?? 0) & 0xFFFF);
            Require(started.Task.Result.Elapsed >= TimeSpan.FromSeconds(1), "a transient writer collision must be retried");
            Require(started.Task.Result.Elapsed < TimeSpan.FromSeconds(3), "the retry must end within its bounded time");
        }
        Equal(1, store.ReadAll().Count);
    });

    private static SetupFactEnvelope SurveyFact(string id) => SetupFactEnvelope.ForSurvey(new HostSurveyFact(
        id, DateTimeOffset.Parse("2026-11-23T12:00:00Z"), SetupOs.Windows, "Windows 11", 26100, SetupArch.X64,
        150_000_000_000L, false, true, true, false, null, [], [], "Dell", false, false, 95));

    private static void Require(bool condition, string message) => Equal(true, condition, message);

    private static void InFactStore(Action<SetupFactStore> check)
    {
        string dir = Path.Combine(Path.GetTempPath(), "cfdw-factstore-" + Guid.NewGuid().ToString("N"));
        try { check(new SetupFactStore(dir)); }
        finally { if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true); }
    }

    private static void ServiceFlowAndProjection()
    {
        string dir = Path.Combine(Path.GetTempPath(), "cfdw-slvsvc-" + Guid.NewGuid().ToString("N"));
        try
        {
            var t0 = DateTimeOffset.Parse("2026-11-23T12:00:00Z");
            var fakeSurvey = new HostSurveyFact("sv-1", t0, SetupOs.Windows, "Windows 11", 26100, SetupArch.X64,
                200_000_000_000L, false, true, true, true, 2, [], [], "Lenovo", false, false, 40);
            var probe = new StubSurveyProbe(fakeSurvey);
            var service = new SolverSetupService(dir, probe, registrationNow: _ => new RegistrationNow(true, "{11111111-1111-1111-1111-111111111111}"));

            // Before survey: status strip reads "Solver: not set up".
            var initialVm = service.Project(hasApiKey: false);
            Equal(SolverReadiness.NotSetUp, initialVm.StatusSummary.Readiness);
            Equal(Labels.SolverNotSetUp, initialVm.StatusSummary.StripLabel);

            // Run survey -> recommends win-wsl-of2512 and lists win-su2-850 under Other options.
            var surveyed = service.RunSurveyAsync(CancellationToken.None).GetAwaiter().GetResult();
            Equal(RouteCatalogue.WinWslOpenFoamId, surveyed.RecommendedRoute?.Id);
            var routeVm = service.Project(RouteCatalogue.WinWslOpenFoamId, hasApiKey: false);
            Equal(1, routeVm.OtherRoutes.Count);
            Equal(RouteCatalogue.WinSu2Id, routeVm.OtherRoutes[0].Id);
            Equal("wsl.base.download", routeVm.CurrentCard?.StepId);

            // Consent + record identify & smoke passing -> projection derives Ready!
            var route = RouteCatalogue.GetRoute(RouteCatalogue.WinWslOpenFoamId);
            var consent = service.RecordConsent("sess-1", route.Id, "wsl.base.download", "GET ...", null, false);
            Equal("wsl.base.download", consent.StepId);

            service.RecordBackendCheck(new BackendCheckFact(
                "bc-id", t0.AddSeconds(10), route.Id, "OpenFOAM", "v2512", "wsl://" + RouteCatalogue.WslDistroName,
                "id-hash-1", true, BackendCheckKind.Identify, true, route.ExpectedBuildId, "Disallowing",
                null, null, null, true, 300, null, "{11111111-1111-1111-1111-111111111111}"));
            service.RecordBackendCheck(new BackendCheckFact(
                "bc-sm", t0.AddSeconds(15), route.Id, "OpenFOAM", "v2512", "wsl://" + RouteCatalogue.WslDistroName,
                "id-hash-1", true, BackendCheckKind.Smoke, true, route.ExpectedBuildId, "Disallowing",
                "courant_mean", 0.222158, 1e-3, true, 4100, null, "{11111111-1111-1111-1111-111111111111}"));

            var readyVm = service.Project(route.Id, hasApiKey: false);
            Equal(SetupScreenKind.Ready, readyVm.Screen);
            Equal(SolverReadiness.Ready, readyVm.StatusSummary.Readiness);
            Equal(Labels.SolverReady, readyVm.StatusSummary.StripLabel);

            // Support report is generated cleanly with zero PII.
            string report = service.BuildSupportReport("1.0.0-test", route.Id);
            Equal(true, report.Contains(route.Id, StringComparison.Ordinal));

            // Every Labels.Solver* constant passes SETUP-04 no-command copy lint!
            string[] solverLabels =
            [
                Labels.SolverNotSetUp,
                Labels.SolverReady,
                Labels.SolverNotReady,
                Labels.SolverSettingUp(3, 8, null),
                Labels.SolverSettingUp(6, 8, 60),
                Labels.SolverUnverifiedDisclosure("OpenFOAM"),
                Labels.SolverUnsignedAppDisclosure,
                Labels.SolverReadySentence("OpenFOAM", "v2512", "4 s", "16:43"),
                Labels.SolverNotReadySentence("drive C: is full", "Free up space and check again"),
                Labels.SolverStepRefused("outside the allow-list")
            ];
            foreach (string s in solverLabels)
                Equal(true, SetupCopyLint.Lint(s).Passed, "SETUP-04 copy lint failed on label: " + s);
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }

    private static void LicenceMustBeShownBeforeAccept()
    {
        string dir = Path.Combine(Path.GetTempPath(), "cfdw-slv-fr124-" + Guid.NewGuid().ToString("N"));
        try
        {
            var t0 = DateTimeOffset.Parse("2026-12-19T12:00:00Z");
            var survey = new HostSurveyFact("sv-fr124", t0, SetupOs.Windows, "Windows 11", 26100, SetupArch.X64,
                200_000_000_000L, false, true, true, true, 2, [], [], "Lenovo", false, false, 40);
            var service = new SolverSetupService(dir, new StubSurveyProbe(survey));
            service.RunSurveyAsync(CancellationToken.None).GetAwaiter().GetResult();

            // Advance to the licensed step (of.install, GPL-3.0).
            var route = RouteCatalogue.GetRoute(RouteCatalogue.WinWslOpenFoamId);
            foreach (string id in new[] { "wsl.base.download", "wsl.base.import", "of.repo" })
            {
                service.RecordStepOutcome(new EnvironmentStepFact(
                    "st-" + id, "sess-fr124", route.Id, route.Version, id, null,
                    t0, t0.AddSeconds(1), StepOutcome.Succeeded, null, 0, false, 0, null, 1000));
            }

            // Projection without shown licences MUST keep CanStart false on a licensed step!
            var unshownVm = service.Project(route.Id, "sess-fr124", hasApiKey: false);
            Equal("of.install", unshownVm.CurrentCard?.StepId);
            Equal(true, unshownVm.CurrentCard?.RequiresTermsAcceptance);
            Equal("GPL-3.0", unshownVm.CurrentCard?.TermsId);
            Equal(false, unshownVm.CurrentCard?.AllRequiredLicencesShown, "FR-124: AllRequiredLicencesShown must be false before shown");
            Equal(false, unshownVm.CurrentCard?.CanStart, "FR-124: CanStart must be false before licence text is shown");
            Equal(1, unshownVm.CurrentCard?.RequiredLicences?.Count ?? 0);
            Equal(false, unshownVm.CurrentCard?.RequiredLicences?[0].Shown ?? true);

            // Service guard MUST refuse recording terms consent when licence text was not shown (or only a different licence was shown)!
            var ofInstall = route.Steps.Single(s => s.Id == "of.install");
            AssertTermsRefused(() =>
                service.RecordConsent("sess-fr124", route.Id, ofInstall.Id, ofInstall.TechnicalCommand, "COPY-1304", termsAccepted: true));
            AssertTermsRefused(() =>
                service.RecordConsent("sess-fr124", route.Id, ofInstall.Id, ofInstall.TechnicalCommand, "COPY-1304", termsAccepted: true,
                    shownTermsIds: new HashSet<string>(StringComparer.Ordinal) { "LGPL-2.1" }));
            AssertTermsRefused(() =>
                service.RecordConsent("sess-fr124", route.Id, ofInstall.Id, ofInstall.TechnicalCommand, null, termsAccepted: false,
                    shownTermsIds: new HashSet<string>(StringComparer.Ordinal) { "GPL-3.0" }));

            // Multi-licence helper: all required licences must be shown (and have text) before AllShown becomes true.
            var su2Download = RouteCatalogue.GetRoute(RouteCatalogue.WinSu2Id).Steps.Single(s => s.Id == "su2.download");
            var unknownLicenceStep = ofInstall with { TermsId = "UNKNOWN-9.9" };
            Equal(false, SolverSetupProjection.EvaluateRequiredLicences([ofInstall, su2Download], null).AllShown);
            Equal(false, SolverSetupProjection.EvaluateRequiredLicences([ofInstall, su2Download], new HashSet<string>(StringComparer.Ordinal) { "GPL-3.0" }).AllShown);
            Equal(true, SolverSetupProjection.EvaluateRequiredLicences([ofInstall, su2Download], new HashSet<string>(StringComparer.Ordinal) { "GPL-3.0", "LGPL-2.1" }).AllShown);
            Equal(false, SolverSetupProjection.EvaluateRequiredLicences([unknownLicenceStep], new HashSet<string>(StringComparer.Ordinal) { "UNKNOWN-9.9" }).AllShown,
                "licence with no registered text can never satisfy AllShown");

            // Once GPL-3.0 has been shown, projection enables CanStart and service accepts RecordConsent!
            var shown = new HashSet<string>(StringComparer.Ordinal) { "GPL-3.0" };
            var shownVm = service.Project(route.Id, "sess-fr124", hasApiKey: false, shownTermsIds: shown);
            Equal(true, shownVm.CurrentCard?.AllRequiredLicencesShown);
            Equal(true, shownVm.CurrentCard?.CanStart);
            var consent = service.RecordConsent("sess-fr124", route.Id, ofInstall.Id, ofInstall.TechnicalCommand, "COPY-1304", termsAccepted: true, shownTermsIds: shown);
            Equal(true, consent.TermsAccepted);
            Equal("COPY-1304", consent.TermsCopyId);
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }

        static void AssertTermsRefused(Action action)
        {
            string? caughtCode = null;
            try { action(); }
            catch (CfdWorkbench.Core.ContractError err) { caughtCode = err.Code; }
            Equal(SolverSetupService.TermsNotShownCode, caughtCode,
                "FR-124: RecordConsent must refuse with SETUP-TERMS-NOT-SHOWN when licence was not shown");
        }
    }

    private static void ExistingQualifiedWslDistroAutoVerifiesReadOnly()
    {
        string dir = Path.Combine(Path.GetTempPath(), "cfdw-slv-existing-" + Guid.NewGuid().ToString("N"));
        try
        {
            var world = new SetupStubWorld { WslOn = true, RebootPending = true };
            world.AddDistro("Ubuntu-24.04");
            world.AddDistro(RouteCatalogue.LegacyArm64WslDistroName);
            world.PreInstall(RouteCatalogue.LegacyArm64WslDistroName);

            // 1. Pure projection with unrelated OS RebootPending == true when WSL 2 + qualified distro already exist:
            //    must NEVER hijack step 3 into NeedsRestart, must report the found WSL solver environment (never "Not found"),
            //    and must advance past steps 1..7 directly to read-only verification ("of.identify").
            string projDir = Path.Combine(dir, "proj-only");
            var projOnlyService = new SolverSetupService(projDir, new StubSurveyProbe(world.Survey()));
            projOnlyService.RunSurveyAsync(CancellationToken.None).GetAwaiter().GetResult();
            var preVm = projOnlyService.Project(RouteCatalogue.WinWslOpenFoamId, hasApiKey: false);
            Equal(SetupScreenKind.StepReady, preVm.Screen, "unrelated OS RebootPending must not block already-active WSL 2 on NeedsRestart");
            Equal("of.identify", preVm.CurrentCard?.StepId, "hand-installed qualified WSL distro must skip install steps straight to read-only identify");
            string solverLineBefore = preVm.SurveyLines.First(r => r.Label == "Solver").Value;
            Equal(false, string.Equals(solverLineBefore, "Not found", StringComparison.Ordinal),
                "Solver survey line must not report 'Not found' when qualified WSL distro exists");
            Equal(true, SetupCopyLint.Lint(solverLineBefore).Passed, "SETUP-04 copy lint on Solver survey line: " + solverLineBefore);

            // 2. Service wired with executor actions (live product / Run read-only check):
            //    RunSurveyAsync must verify the already-installed OpenFOAM v2512 packages + Identify + Smoke read-only
            //    (zero downloads, zero imports, zero elevation) and transition straight to Ready!
            string execDir = Path.Combine(dir, "exec-auto");
            var liveLikeService = new SolverSetupService(
                Path.Combine(execDir, "solver-setup"),
                new WorldSurveyProbe(world),
                setupActions: world,
                executorOptions: new SetupExecutorOptions(execDir, RouteCatalogue.WslDistroName));
            liveLikeService.RunSurveyAsync(CancellationToken.None).GetAwaiter().GetResult();

            var readyVm = liveLikeService.Project(RouteCatalogue.WinWslOpenFoamId, hasApiKey: false);
            Equal(SetupScreenKind.Ready, readyVm.Screen, "already-installed qualified WSL OpenFOAM distro must auto-verify to Ready on read-only survey");
            Equal(SolverReadiness.Ready, readyVm.StatusSummary.Readiness);
            string solverLineReady = readyVm.SurveyLines.First(r => r.Label == "Solver").Value;
            Equal(true, solverLineReady.Contains("OpenFOAM v2512", StringComparison.Ordinal),
                "Ready projection must name OpenFOAM v2512 in Solver survey line, got: " + solverLineReady);
            Equal(0, world.ElevationCalls, "read-only verification must never elevate");
            Equal(false, world.Calls.Any(c => c.StartsWith("download ", StringComparison.Ordinal) || c.StartsWith("import ", StringComparison.Ordinal)),
                "read-only verification must never download or import");

            // 3. Negative boundary A (SETUP-07): non-pinned package SHA-256 on an existing qualified distro MUST NOT verify Ready!
            var tamperedWorld = new SetupStubWorld { WslOn = true, RebootPending = false, CommonSha = new string('0', 64) };
            tamperedWorld.AddDistro(RouteCatalogue.LegacyArm64WslDistroName);
            tamperedWorld.PreInstall(RouteCatalogue.LegacyArm64WslDistroName);
            string tamperedDir = Path.Combine(dir, "tampered-pkg");
            var tamperedService = new SolverSetupService(
                Path.Combine(tamperedDir, "solver-setup"),
                new WorldSurveyProbe(tamperedWorld),
                setupActions: tamperedWorld,
                executorOptions: new SetupExecutorOptions(tamperedDir, RouteCatalogue.WslDistroName));
            tamperedService.RunSurveyAsync(CancellationToken.None).GetAwaiter().GetResult();
            var tamperedVm = tamperedService.Project(RouteCatalogue.WinWslOpenFoamId, hasApiKey: false);
            Equal(false, tamperedVm.Screen == SetupScreenKind.Ready, "non-pinned package SHA-256 must never auto-verify Ready (SETUP-07)");
            Equal(false, tamperedVm.StatusSummary.Readiness == SolverReadiness.Ready);

            // 4. Negative boundary B (SETUP-08): failing smoke check on an existing qualified distro MUST NOT verify Ready!
            var badSmokeWorld = new SetupStubWorld { WslOn = true, RebootPending = false, FailStep = "smoke.openfoam" };
            badSmokeWorld.AddDistro(RouteCatalogue.LegacyArm64WslDistroName);
            badSmokeWorld.PreInstall(RouteCatalogue.LegacyArm64WslDistroName);
            string badSmokeDir = Path.Combine(dir, "bad-smoke");
            var badSmokeService = new SolverSetupService(
                Path.Combine(badSmokeDir, "solver-setup"),
                new WorldSurveyProbe(badSmokeWorld),
                setupActions: badSmokeWorld,
                executorOptions: new SetupExecutorOptions(badSmokeDir, RouteCatalogue.WslDistroName));
            badSmokeService.RunSurveyAsync(CancellationToken.None).GetAwaiter().GetResult();
            var badSmokeVm = badSmokeService.Project(RouteCatalogue.WinWslOpenFoamId, hasApiKey: false);
            Equal(false, badSmokeVm.Screen == SetupScreenKind.Ready, "failed smoke check must never derive Ready (SETUP-08)");

            // 5. Negative boundary C: genuine wsl.enable == NeedsRestart + RebootPending == true with 0 WSL 2 distros MUST block on NeedsRestart!
            var route = RouteCatalogue.GetRoute(RouteCatalogue.WinWslOpenFoamId);
            var genuineRebootWorld = new SetupStubWorld { WslOn = true, RebootPending = true };
            string rebootDir = Path.Combine(dir, "genuine-reboot");
            var rebootService = new SolverSetupService(rebootDir, new WorldSurveyProbe(genuineRebootWorld));
            rebootService.RunSurveyAsync(CancellationToken.None).GetAwaiter().GetResult();
            rebootService.RecordStepOutcome(new EnvironmentStepFact(
                "st-wsl-en", "sess-rb", route.Id, route.Version, "wsl.enable", "c-rb",
                DateTimeOffset.UtcNow.AddSeconds(-5), DateTimeOffset.UtcNow, StepOutcome.NeedsRestart, null, 0, true, 0, null, 5000));
            var rebootVm = rebootService.Project(route.Id, "sess-rb", hasApiKey: false);
            Equal(SetupScreenKind.NeedsRestart, rebootVm.Screen, "genuine wsl.enable -> NeedsRestart before reboot must still require os.restart");
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }

    private sealed class StubSurveyProbe(HostSurveyFact fact) : IHostSurveyProbe
    {
        public Task<HostSurveyFact> SurveyAsync(CancellationToken cancellationToken, IProgress<SetupWait?>? watcher = null) => Task.FromResult(fact);
    }

    private sealed class WorldSurveyProbe(SetupStubWorld world) : IHostSurveyProbe
    {
        public Task<HostSurveyFact> SurveyAsync(CancellationToken cancellationToken, IProgress<SetupWait?>? watcher = null) => Task.FromResult(world.Survey());
    }
}
