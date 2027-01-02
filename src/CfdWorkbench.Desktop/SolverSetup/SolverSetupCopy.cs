namespace CfdWorkbench.Desktop.SolverSetup;

/// <summary>
/// Plain-words Guided Solver Setup UI copy constants (Ruling 69, DESIGN.md COPY-766..805 proposed).
/// Every constant here is user-facing copy outside the Technical details command slot and MUST pass
/// <see cref="CfdWorkbench.Core.SolverSetup.SetupCopyLint.Lint"/> (SETUP-04 zero commands to type).
/// </summary>
public static class SolverSetupCopy
{
    public const string VerbTitle = "Set up a solver";                                                      // COPY-766
    public const string TabTitle = "Solver setup";                                                          // COPY-767
    public const string StripNotSetUp = "Solver: not set up";                                               // COPY-768
    public const string StripReady = "Solver: Ready";                                                       // COPY-769
    public const string StripNotReady = "Solver: not ready";                                                // COPY-770
    public const string StripRestartNeeded = "Solver: restart needed";                                      // COPY-771
    public const string StripDecide = "Solver: decide";                                                     // COPY-772
    public const string StripBlocked = "Solver: blocked";                                                   // COPY-773

    public const string RouteHeading = "No solver is set up on this computer yet";                          // COPY-774
    public const string RouteLead = "Your designs and the quick analyses work without one. A solver is needed for full CFD runs."; // COPY-775
    public const string RecommendedBadge = "Suggested";                                                     // COPY-776
    public const string OtherOptionsHeading = "Other options";                                              // COPY-777
    public const string SwitchRouteButton = "Use this route instead";                                       // COPY-778
    public const string StartSetupButton = "Start setup";                                                   // COPY-779
    public const string NotNowButton = "Not now";                                                           // COPY-780
    public const string StartStepButton = "Start this step";                                                // COPY-781
    public const string AcceptAndStartButton = "I accept — start this step";                                // COPY-782

    public const string TechnicalDetailsHeading = "Technical details";                                      // COPY-783
    public const string CopyDetailsButton = "Copy details";                                                 // COPY-784
    public const string CopyReportButton = "Copy a report";                                                 // COPY-785
    public const string ReportCopiedStatus = "Report copied to clipboard without user names, paths, or keys."; // COPY-786
    public const string DetailsCopiedStatus = "Technical details copied to clipboard.";

    public const string NeedsAdminBadge = "Administrator approval required";                                // COPY-787
    public const string NoAdminBadge = "No administrator approval";                                         // COPY-788
    public const string NeedsRestartBadge = "Restart required afterwards";                                  // COPY-789
    public const string NoRestartBadge = "No restart";                                                      // COPY-790

    public const string ExistingUnverifiedHeading = "Existing solver found, but it is not the tested build"; // COPY-791
    public const string InstallTestedButton = "Install the tested build";                                   // COPY-792
    public const string UseMineAnywayButton = "Use mine anyway";                                            // COPY-793
    public const string InstallTestedNote = "Your own copy stays where it is. The tested copy is checked file by file."; // COPY-794

    public const string NeedsRestartHeading = "Restart needed";                                             // COPY-795
    public const string RestartLaterButton = "I'll restart later";                                          // COPY-797

    public const string CheckAgainButton = "Check again";                                                   // COPY-798
    public const string TryStepAgainButton = "Try this step again";                                         // COPY-798
    public const string TryAgainAndGoOnButton = "Try again and go on with the remaining steps";             // COPY-2764
    public const string WaitTryAgainButton = "Try again";                                                   // COPY-2765
    public const string CauseHeading = "What happened";                                                     // COPY-799
    public const string NextStepHeading = "Next step";                                                      // COPY-799
    public const string OutputExcerptHeading = "Last lines of output";                                      // COPY-799

    public const string ReadyHeading = "Ready";                                                             // COPY-800
    public const string BackToAnalysisButton = "Back to my analysis";                                       // COPY-800
    public const string DoneButton = "Done";                                                                // COPY-800
    public const string RemoveConfirmButton = "Remove it";                                                   // COPY-2773
    public const string RemoveKeepButton = "Keep it";                                                       // COPY-2774
    public const string RemoveInstalledButton = "Remove what setup installed…";                             // COPY-800

    public const string AssistantAskHeading = "Ask about this step";                                        // COPY-801
    public const string AssistantExplainHeading = "Explain this failure";                                   // COPY-801
    public const string AssistantBadge = "Assistant";
    public const string AssistantDisclosure = "Explains steps and errors in plain words. It can be wrong. It cannot run anything or change your computer."; // COPY-802
    public const string AssistantNoKeyNotice = "No API key configured — every setup step, known error, and Copy a report work without it."; // COPY-803
    public const string AssistantOfflineNote = "Setup works the same without the assistant: every step, every known error, and Copy a report."; // COPY-804
    public const string AssistantOffPlaceholder = "Assistant off — setup works without it";
    public const string AssistantAskPlaceholder = "Ask a question about this step…";
    public const string AssistantAskButton = "Ask";
    public const string AssistantUseSuggestion = "Use this suggestion";

    public const string RefreshSurveyButton = "Run read-only check";                                        // COPY-805
    public const string HeaderNotSetUp = "Status: Not set up";                                              // COPY-805
    public const string HeaderSettingUp = "Status: Setting up";                                             // COPY-805
    public const string HeaderReady = "Status: Ready";                                                      // COPY-805
    public const string HeaderNeedsRestart = "Status: Restart needed";
    public const string HeaderNotReady = "Status: Not ready";
    public const string HeaderBlocked = "Status: Blocked";
    public const string HeaderDecide = "Status: Existing install";

    public const string SurveySectionHeading = "What CFD Workbench found on this computer";
    public const string SurveyNotRunNote = "No check has been recorded yet. Click Run read-only check to inspect this computer without changing anything.";
    public const string RestartLaterStatus = "Nothing is lost. Restart when ready and reopen CFD Workbench to continue.";
    public const string StepConsentRecordedStatus = "Consent recorded with technical details shown.";
    public const string UnverifiedAcceptedStatus = "Unverified install accepted. Runs will be marked unverified install.";
    public const string ReadyCaseCodeLabel = "Case code";
    public const string ReadyCaseCodeValue = "Switched off and checked (Disallowing)";
    public const string TermsHeading = "Licence (shown as written by its authors):";
    public const string NoRouteHeading = "No supported solver route on this computer";

    // Ruling 340 (FR-113): the primary button runs the step. The run's own lines (done, skipped, refused) are SetupRunCopy.
    public const string StopRunButton = "Stop";                                                             // COPY-1236
    public const string RunProgressFormat = "Step {0} of {1}: {2}…";                                         // COPY-1237
    public const string RunBytesFormat = "{0} of {1} MB";                                                    // COPY-1238
    public const string RouteNotRunHere = "This app does not run this route's steps yet. Choose the WSL route under Other options."; // COPY-1239
    public const string CacheSizeFormat = "Setup keeps the downloaded Ubuntu image ({0} MB) to continue from it. It is deleted when the solver passes its check."; // COPY-1240

    // FR-119 (Ruling 346 item 2): the whole list first, then one action that runs every step still to do.
    public const string PlanHeading = "What setup does";                                                    // COPY-1301
    public const string PlanLead = "Run all remaining steps runs these steps in order. Each step first checks whether it is already done. Setup stops only for a licence for you to accept, for the Windows administrator prompt, for a restart, or when a step fails. You can also start one step at a time."; // COPY-1302
    public const string RunAllButton = "Run all remaining steps";                                           // COPY-1303
    public const string AcceptAndRunAllButton = "I accept — run all remaining steps";                       // COPY-1304
    public const string StoppedForLicenceFormat = "Setup stopped at step {0}, {1}: read its licence, then choose I accept — run all remaining steps."; // COPY-1305
    public const string PlanLicenceFormat = "Licence: {0}, shown at this step for you to accept";           // COPY-1306
    public const string PlanDone = "Done";                                                                  // COPY-1307
    public const string PlanDownloadFormat = "{0} download";                                                // COPY-1308

    // FR-124 (Security lens finding 3): licence text must be opened/shown on screen before Accept is enabled.
    public const string ShowLicenceHeader = "Show licence text";                                            // COPY-1630
    public const string ShowLicenceHeaderFormat = "Show licence text ({0})";                                // COPY-1631
    public const string ReadLicenceBeforeAcceptHint = "Open and read each licence above before accepting."; // COPY-1632
    public const string LicenceTextUnavailableHint = "Licence text is unavailable, so this step cannot be accepted."; // COPY-1633
    public const string OneLicenceRemaining = "1 licence remaining.";
    public const string LicencesRemainingFormat = "{0} licences remaining.";
    public const string LicenceAcceptanceReady = "All required licence texts have been shown. Ready to accept.";
    public const string ContinueSetupButton = "Continue solver setup";
    public const string DeferSetupButton = "Later";
    public const string ResumeSurveyFailed = "The setup check could not finish. Choose " + RefreshSurveyButton + " in Solver setup to try again.";
    public const string ResumeStepFormat = "Solver setup was interrupted. Next step: {0}. {1}.";

    public static string LicenceCount(int remaining) => remaining == 1 ? OneLicenceRemaining
        : string.Format(System.Globalization.CultureInfo.InvariantCulture, LicencesRemainingFormat, remaining);

    public static string ResumeStep(string title, bool needsAdmin) =>
        string.Format(System.Globalization.CultureInfo.InvariantCulture, ResumeStepFormat, title,
            needsAdmin ? NeedsAdminBadge : NoAdminBadge);

    public static string ShowLicenceHeaderFor(string licence) =>
        string.Format(System.Globalization.CultureInfo.InvariantCulture, ShowLicenceHeaderFormat, licence);

    public static string StoppedForLicence(int step, string title) =>
        string.Format(System.Globalization.CultureInfo.InvariantCulture, StoppedForLicenceFormat, step, title);

    public static string PlanLicence(string licence) =>
        string.Format(System.Globalization.CultureInfo.InvariantCulture, PlanLicenceFormat, licence);

    public static string PlanDownload(string size) =>
        string.Format(System.Globalization.CultureInfo.InvariantCulture, PlanDownloadFormat, size);

    public static string RunProgress(int step, int total, string title) =>
        string.Format(System.Globalization.CultureInfo.InvariantCulture, RunProgressFormat, step, total, title);

    public static string CacheSize(long bytes) =>
        string.Format(System.Globalization.CultureInfo.InvariantCulture, CacheSizeFormat, Math.Max(1, Math.Round(bytes / 1e6)));

    public static string RunBytes(long done, long total) =>
        string.Format(System.Globalization.CultureInfo.InvariantCulture, RunBytesFormat, Math.Round(done / 1e6), Math.Round(total / 1e6));

    /// <summary>Every user-facing string constant for automated SETUP-04 no-command copy lint.</summary>
    public static IReadOnlyList<(string Name, string Text)> AllUserFacingCopy() =>
    [
        (nameof(VerbTitle), VerbTitle),
        (nameof(TabTitle), TabTitle),
        (nameof(StripNotSetUp), StripNotSetUp),
        (nameof(StripReady), StripReady),
        (nameof(StripNotReady), StripNotReady),
        (nameof(StripRestartNeeded), StripRestartNeeded),
        (nameof(StripDecide), StripDecide),
        (nameof(StripBlocked), StripBlocked),
        (nameof(RouteHeading), RouteHeading),
        (nameof(RouteLead), RouteLead),
        (nameof(RecommendedBadge), RecommendedBadge),
        (nameof(OtherOptionsHeading), OtherOptionsHeading),
        (nameof(SwitchRouteButton), SwitchRouteButton),
        (nameof(StartSetupButton), StartSetupButton),
        (nameof(NotNowButton), NotNowButton),
        (nameof(StartStepButton), StartStepButton),
        (nameof(AcceptAndStartButton), AcceptAndStartButton),
        (nameof(TechnicalDetailsHeading), TechnicalDetailsHeading),
        (nameof(CopyDetailsButton), CopyDetailsButton),
        (nameof(CopyReportButton), CopyReportButton),
        (nameof(ReportCopiedStatus), ReportCopiedStatus),
        (nameof(DetailsCopiedStatus), DetailsCopiedStatus),
        (nameof(NeedsAdminBadge), NeedsAdminBadge),
        (nameof(NoAdminBadge), NoAdminBadge),
        (nameof(NeedsRestartBadge), NeedsRestartBadge),
        (nameof(NoRestartBadge), NoRestartBadge),
        (nameof(ExistingUnverifiedHeading), ExistingUnverifiedHeading),
        (nameof(InstallTestedButton), InstallTestedButton),
        (nameof(UseMineAnywayButton), UseMineAnywayButton),
        (nameof(InstallTestedNote), InstallTestedNote),
        (nameof(NeedsRestartHeading), NeedsRestartHeading),
        (nameof(RestartLaterButton), RestartLaterButton),
        (nameof(CheckAgainButton), CheckAgainButton),
        (nameof(TryStepAgainButton), TryStepAgainButton),
        (nameof(TryAgainAndGoOnButton), TryAgainAndGoOnButton),
        (nameof(WaitTryAgainButton), WaitTryAgainButton),
        (nameof(CauseHeading), CauseHeading),
        (nameof(NextStepHeading), NextStepHeading),
        (nameof(OutputExcerptHeading), OutputExcerptHeading),
        (nameof(ReadyHeading), ReadyHeading),
        (nameof(BackToAnalysisButton), BackToAnalysisButton),
        (nameof(DoneButton), DoneButton),
        (nameof(RemoveConfirmButton), RemoveConfirmButton),
        (nameof(RemoveKeepButton), RemoveKeepButton),
        (nameof(RemoveInstalledButton), RemoveInstalledButton),
        (nameof(AssistantAskHeading), AssistantAskHeading),
        (nameof(AssistantExplainHeading), AssistantExplainHeading),
        (nameof(AssistantBadge), AssistantBadge),
        (nameof(AssistantDisclosure), AssistantDisclosure),
        (nameof(AssistantNoKeyNotice), AssistantNoKeyNotice),
        (nameof(AssistantOfflineNote), AssistantOfflineNote),
        (nameof(AssistantOffPlaceholder), AssistantOffPlaceholder),
        (nameof(AssistantAskPlaceholder), AssistantAskPlaceholder),
        (nameof(AssistantAskButton), AssistantAskButton),
        (nameof(AssistantUseSuggestion), AssistantUseSuggestion),
        (nameof(RefreshSurveyButton), RefreshSurveyButton),
        (nameof(HeaderNotSetUp), HeaderNotSetUp),
        (nameof(HeaderSettingUp), HeaderSettingUp),
        (nameof(HeaderReady), HeaderReady),
        (nameof(HeaderNeedsRestart), HeaderNeedsRestart),
        (nameof(HeaderNotReady), HeaderNotReady),
        (nameof(HeaderBlocked), HeaderBlocked),
        (nameof(HeaderDecide), HeaderDecide),
        (nameof(SurveySectionHeading), SurveySectionHeading),
        (nameof(SurveyNotRunNote), SurveyNotRunNote),
        (nameof(RestartLaterStatus), RestartLaterStatus),
        (nameof(StepConsentRecordedStatus), StepConsentRecordedStatus),
        (nameof(UnverifiedAcceptedStatus), UnverifiedAcceptedStatus),
        (nameof(ReadyCaseCodeLabel), ReadyCaseCodeLabel),
        (nameof(ReadyCaseCodeValue), ReadyCaseCodeValue),
        (nameof(TermsHeading), TermsHeading),
        (nameof(NoRouteHeading), NoRouteHeading),
        (nameof(StopRunButton), StopRunButton),
        (nameof(RunProgressFormat), RunProgressFormat),
        (nameof(RunBytesFormat), RunBytesFormat),
        (nameof(RouteNotRunHere), RouteNotRunHere),
        (nameof(CacheSizeFormat), CacheSizeFormat),
        (nameof(PlanHeading), PlanHeading),
        (nameof(PlanLead), PlanLead),
        (nameof(RunAllButton), RunAllButton),
        (nameof(AcceptAndRunAllButton), AcceptAndRunAllButton),
        (nameof(StoppedForLicenceFormat), StoppedForLicenceFormat),
        (nameof(PlanLicenceFormat), PlanLicenceFormat),
        (nameof(PlanDone), PlanDone),
        (nameof(PlanDownloadFormat), PlanDownloadFormat),
        (nameof(ShowLicenceHeader), ShowLicenceHeader),
        (nameof(ShowLicenceHeaderFormat), ShowLicenceHeaderFormat),
        (nameof(ReadLicenceBeforeAcceptHint), ReadLicenceBeforeAcceptHint),
        (nameof(LicenceTextUnavailableHint), LicenceTextUnavailableHint),
        (nameof(OneLicenceRemaining), OneLicenceRemaining),
        (nameof(LicencesRemainingFormat), LicencesRemainingFormat),
        (nameof(LicenceAcceptanceReady), LicenceAcceptanceReady),
        (nameof(ContinueSetupButton), ContinueSetupButton),
        (nameof(DeferSetupButton), DeferSetupButton),
        (nameof(ResumeSurveyFailed), ResumeSurveyFailed),
        (nameof(ResumeStepFormat), ResumeStepFormat)
    ];
}
