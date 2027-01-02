using CfdWorkbench.Core.SolverSetup;

namespace CfdWorkbench.Analysis.SolverSetup;

public sealed record SurveyRunResult(
    HostSurveyFact Survey,
    RouteDefinition? RecommendedRoute,
    IReadOnlyList<RouteDefinition> AvailableRoutes,
    string? BlockerCauseCode);

/// <summary>
/// Guided Solver Setup orchestrator combining <see cref="SetupFactStore"/>, <see cref="IHostSurveyProbe"/>,
/// <see cref="SolverLauncher"/>, and the pure Core policy/selector.
/// </summary>
public sealed class SolverSetupService
{
    /// <summary>Refusal code when consent is attempted for a licensed step whose licence text has not been shown (FR-124).</summary>
    public const string TermsNotShownCode = "SETUP-TERMS-NOT-SHOWN";

    private readonly SetupFactStore store;
    private readonly IHostSurveyProbe surveyProbe;
    private readonly SolverLauncher launcher;

    public SolverSetupService(
        string? storeDirectory = null,
        IHostSurveyProbe? surveyProbe = null,
        IProcessRunner? processRunner = null,
        ISetupActions? setupActions = null,
        SetupExecutorOptions? executorOptions = null,
        ReadRegistration? registrationNow = null)
    {
        RouteCatalogue.VerifyManifest();
        store = new SetupFactStore(storeDirectory);
        this.surveyProbe = surveyProbe ?? CreateDefaultSurveyProbe();
        launcher = new SolverLauncher(store.DirectoryPath, processRunner);
        // Real actions on this computer only for the product's own service: one built with a store, a probe or a runner of its
        // own (every check) acts only through the actions it is given, so a forgotten stub can never download, import or elevate.
        bool productService = storeDirectory is null && surveyProbe is null && processRunner is null;
        var options = executorOptions ?? SetupExecutorOptions.Product();
        ISetupActions? actions = setupActions ?? (productService ? NewProductActions(options) : null);
        Executor = actions is null ? null : new SetupExecutor(store, actions, options);
        // With nothing to read through, nobody can tell which Linux is there, so nothing of one is Ready.
        Registration = registrationNow ?? (actions is null ? _ => new RegistrationNow(false, null) : SetupExecutor.ReadingFrom(actions));
    }

    /// <summary>
    /// The actions the product's own service acts through: this computer's, on Windows. A test harness that builds the product
    /// service (the Desktop harness, Ruling 346) replaces them with refusing actions unless its live flag is set.
    /// </summary>
    public static Func<SetupExecutorOptions, ISetupActions?> NewProductActions { get; set; } =
        options => OperatingSystem.IsWindows() ? new WindowsSetupActions(options) : null;

    /// <summary>The step executor the window drives (Ruling 340); null for a service given no actions (it records consent only).</summary>
    public SetupExecutor? Executor { get; }

    public SetupFactStore Store => store;
    public SolverLauncher Launcher => launcher;

    public static IHostSurveyProbe CreateDefaultSurveyProbe() =>
        new WindowsHostSurveyProbe();

    /// <summary>Closes any interrupted attempts from a prior crash/restart.</summary>
    public IReadOnlyList<SetupFactEnvelope> RecoverOnLaunch(DateTimeOffset? nowUtc = null)
    {
        return store.RecoverInterruptedOnLaunch(nowUtc);
    }

    /// <summary>
    /// Runs the read-only host survey without consent and appends a <see cref="HostSurveyFact"/>. With <paramref name="verifyExisting"/> it
    /// then starts and tests an OpenFOAM that is installed but not yet tested; the look before a retry does not, because the step the
    /// person asked for may be that very start or test.
    /// </summary>
    public async Task<SurveyRunResult> RunSurveyAsync(
        CancellationToken cancellationToken = default, IProgress<SetupWait?>? watcher = null, bool verifyExisting = true)
    {
        var survey = await surveyProbe.SurveyAsync(cancellationToken, watcher);
        await Task.Run(() => store.Append(SetupFactEnvelope.ForSurvey(survey)), cancellationToken).ConfigureAwait(false);
        if (verifyExisting && Executor is not null &&
            survey.Os == SetupOs.Windows &&
            RouteCatalogue.QualifiedWslDistro(survey.WslDistros) is not null &&
            !StepSelector.IsReady(RouteCatalogue.GetRoute(RouteCatalogue.WinWslOpenFoamId), store.ReadAll(), Registration))
        {
            try
            {
                await Executor.TryVerifyExistingReadOnlyAsync(survey, cancellationToken, watcher);
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
            {
                // Keep survey read-only and non-throwing when package check is unavailable or stubbed by a refusing test double.
            }
        }
        var (recommended, blocker) = StepSelector.RecommendRoute(survey);
        var available = StepSelector.AvailableRoutes(survey);
        return new SurveyRunResult(survey, recommended, available, blocker);
    }

    /// <summary>
    /// The window shows that Windows has to restart: noted once in each boot, so that after the restart setup knows that it happened. The
    /// executor writes the same note when a run stops there.
    /// </summary>
    public void NoteRestartShown(string sessionId)
    {
        var facts = store.ReadAll();
        var survey = facts.LastOrDefault(f => f.Kind == SetupFactEnvelope.KindSurvey && f.Survey is not null)?.Survey;
        var route = RouteCatalogue.GetRoute(RouteCatalogue.WinWslOpenFoamId);
        if (survey is null || WslReadiness.Judge(route.Id, survey, facts) != WslState.RestartNeeded || WslReadiness.RestartIsNoted(route.Id, survey, facts)) return;
        var at = DateTimeOffset.UtcNow;
        store.Append(SetupFactEnvelope.ForStep(new EnvironmentStepFact(
            "step-" + Guid.NewGuid().ToString("N")[..12], sessionId, route.Id, route.Version, "os.restart", null, at, at,
            StepOutcome.NeedsRestart, null, null, false, 0, null, 0, null, SetupRunCopy.RestartNeeded, survey.BootId)));
    }

    public ConsentRecordFact RecordConsent(
        string sessionId,
        string routeId,
        string stepId,
        string technicalCommandShown,
        string? termsCopyId,
        bool termsAccepted,
        IReadOnlySet<string>? shownTermsIds = null)
    {
        var route = RouteCatalogue.GetRoute(routeId);
        var step = route.Steps.FirstOrDefault(s => s.Id == stepId);
        if (step is null && !route.UndoStepIds.Contains(stepId, StringComparer.Ordinal))
            throw new Core.ContractError("SETUP-STEP-UNKNOWN", $"Step '{stepId}' does not belong to route '{routeId}'.");

        if (step is not null && !string.IsNullOrEmpty(step.TermsId))
        {
            string? termsText = RouteCatalogue.TermsTextFor(step.TermsId);
            bool shown = !string.IsNullOrWhiteSpace(termsText)
                && shownTermsIds is not null
                && shownTermsIds.Contains(step.TermsId);
            if (!termsAccepted || !shown)
            {
                throw new Core.ContractError(
                    TermsNotShownCode,
                    $"Licence '{step.TermsId}' for step '{stepId}' must be shown on screen before consent can be accepted.");
            }
        }

        var consent = new ConsentRecordFact(
            ConsentId: "consent-" + Guid.NewGuid().ToString("N")[..12],
            AtUtc: DateTimeOffset.UtcNow,
            SessionId: sessionId,
            RouteId: routeId,
            StepId: stepId,
            TechnicalCommandShown: technicalCommandShown,
            TermsCopyId: termsCopyId,
            TermsAccepted: termsAccepted);
        store.Append(SetupFactEnvelope.ForConsent(consent));
        return consent;
    }

    public InstallAcceptanceFact AcceptUnverifiedInstall(
        string routeId,
        string installIdentitySha256,
        string disclosureCopyId = "COPY-UNVERIFIED-INSTALL")
    {
        RouteCatalogue.GetRoute(routeId);
        var fact = new InstallAcceptanceFact(
            FactId: "acc-" + Guid.NewGuid().ToString("N")[..12],
            AtUtc: DateTimeOffset.UtcNow,
            InstallIdentitySha256: installIdentitySha256,
            RouteId: routeId,
            DisclosureCopyId: disclosureCopyId);
        store.Append(SetupFactEnvelope.ForAcceptance(fact));
        return fact;
    }

    public void RecordStepOutcome(EnvironmentStepFact stepFact) =>
        store.Append(SetupFactEnvelope.ForStep(stepFact));

    public void RecordBackendCheck(BackendCheckFact checkFact) =>
        store.Append(SetupFactEnvelope.ForCheck(checkFact));

    /// <summary>Reads which Linux is there now; every reader of the stored checks asks it at that moment.</summary>
    public ReadRegistration Registration { get; }

    /// <summary>What the stored test is worth now.</summary>
    public StoredTest JudgeStoredTest() => StepSelector.JudgeStoredTest(store.ReadAll(), Registration);

    public SolverSetupViewModel Project(
        string? selectedRouteId = null,
        string? sessionId = null,
        bool hasApiKey = false,
        IReadOnlySet<string>? shownTermsIds = null)
    {
        var facts = store.ReadAll();
        // An attempt whose end could not be written (a full disk) is over when no run is going: it must not keep the next one from starting.
        // The next run writes its end; here it is only read so.
        if (!SetupExecutor.RunIsGoing(store)) facts = [.. facts, .. StepSelector.CloseInterrupted(facts, DateTimeOffset.UtcNow)];
        HostSurveyFact? latestSurvey = null;
        for (int i = facts.Count - 1; i >= 0; i--)
        {
            if (facts[i].Kind == SetupFactEnvelope.KindSurvey && facts[i].Survey is not null)
            {
                latestSurvey = facts[i].Survey;
                break;
            }
        }

        RouteDefinition? route = null;
        if (!string.IsNullOrWhiteSpace(selectedRouteId) && RouteCatalogue.TryGetRoute(selectedRouteId, out var explicitRoute))
            route = explicitRoute;
        else if (latestSurvey is not null)
            route = StepSelector.RecommendRoute(latestSurvey).Route;

        return SolverSetupProjection.Build(route, latestSurvey, facts, Registration, sessionId, hasApiKey, shownTermsIds);
    }

    public string BuildSupportReport(string appVersion, string? selectedRouteId = null, IReadOnlyList<string>? extraSecrets = null)
    {
        var facts = store.ReadAll();
        HostSurveyFact? latestSurvey = null;
        for (int i = facts.Count - 1; i >= 0; i--)
        {
            if (facts[i].Kind == SetupFactEnvelope.KindSurvey && facts[i].Survey is not null)
            {
                latestSurvey = facts[i].Survey;
                break;
            }
        }

        RouteDefinition? route = null;
        if (!string.IsNullOrWhiteSpace(selectedRouteId) && RouteCatalogue.TryGetRoute(selectedRouteId, out var explicitRoute))
            route = explicitRoute;
        else if (latestSurvey is not null)
            route = StepSelector.RecommendRoute(latestSurvey).Route;

        return SetupReportBuilder.BuildReport(
            appVersion, route, latestSurvey, facts,
            currentUserName: Environment.UserName,
            currentMachineName: Environment.MachineName,
            extraSecrets: extraSecrets);
    }

    public AssistantValidationResult ValidateAssistantResponse(string rawJson, AssistantValidationContext context) =>
        SetupAssistantValidator.Validate(rawJson, context);
}
