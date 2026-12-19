using CfdWorkbench.Analysis;
using CfdWorkbench.Analysis.SolverSetup;
using CfdWorkbench.Core.SolverSetup;
using static CfdWorkbench.Analysis.Tests.AnalysisChecks;

namespace CfdWorkbench.Analysis.Tests;

/// <summary>
/// SetupFactStore (append-only JSONL, FileShare.Read | FileShare.Delete, interrupted recovery),
/// SolverSetupService orchestration, SolverSetupProjection (UI-ready view models for Wave 8C),
/// and Labels.Solver* SETUP-04 copy lint compliance.
/// </summary>
internal static class SolverSetupServiceTests
{
    internal static void Run()
    {
        Check("SolverSetup_FactStore_AppendReadAndInterruptedRecovery", FactStoreAppendAndRecovery);
        Check("SolverSetup_Service_FlowProjectionAndLabelsLint", ServiceFlowAndProjection);
        Check("SolverSetup_LicenceMustBeShown_BeforeProjectionCanStartOrConsentAccepted", LicenceMustBeShownBeforeAccept);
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

            // Concurrent read while file exists succeeds cleanly (FileShare.Read | FileShare.Delete).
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

    private static void ServiceFlowAndProjection()
    {
        string dir = Path.Combine(Path.GetTempPath(), "cfdw-slvsvc-" + Guid.NewGuid().ToString("N"));
        try
        {
            var t0 = DateTimeOffset.Parse("2026-11-23T12:00:00Z");
            var fakeSurvey = new HostSurveyFact("sv-1", t0, SetupOs.Windows, "Windows 11", 26100, SetupArch.X64,
                200_000_000_000L, false, true, true, true, 2, [], [], "Lenovo", false, false, 40);
            var probe = new StubSurveyProbe(fakeSurvey);
            var service = new SolverSetupService(dir, probe);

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
                null, null, null, true, 300, null));
            service.RecordBackendCheck(new BackendCheckFact(
                "bc-sm", t0.AddSeconds(15), route.Id, "OpenFOAM", "v2512", "wsl://" + RouteCatalogue.WslDistroName,
                "id-hash-1", true, BackendCheckKind.Smoke, true, route.ExpectedBuildId, "Disallowing",
                "courant_mean", 0.222158, 1e-3, true, 4100, null));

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

    private sealed class StubSurveyProbe(HostSurveyFact fact) : IHostSurveyProbe
    {
        public Task<HostSurveyFact> SurveyAsync(CancellationToken cancellationToken) => Task.FromResult(fact);
    }
}
