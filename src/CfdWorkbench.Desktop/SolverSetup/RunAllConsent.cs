using CfdWorkbench.Analysis.SolverSetup;
using CfdWorkbench.Core.SolverSetup;

namespace CfdWorkbench.Desktop.SolverSetup;

/// <summary>
/// What one click on Run all remaining steps consents to (FR-119, Ruling 346 item 2), as the executor asks it step by step:
/// every step still to do that has no licence, each recorded as its own consent with its technical command, as the console's run
/// does. A step with a licence runs only when it is the step whose card showed that licence when the person clicked (the accept
/// button); any other licence stops the run before the step, for the person to read it. The executor itself stops at a restart and
/// at a failure, and Windows' own administrator prompt is the person's consent to the elevated step (choosing No stops the run).
/// </summary>
internal sealed class RunAllConsent(
    SolverSetupService service,
    string sessionId,
    string routeId,
    string? acceptedTermsStepId,
    IReadOnlySet<string>? shownTermsIds = null)
{
    /// <summary>The licence copy the accept button shows, recorded with an accepted licence.</summary>
    public const string AcceptCopyId = "COPY-1304";

    /// <summary>The step the run stopped at for its licence; null when it did not.</summary>
    public StepDefinition? StoppedForLicence { get; private set; }

    public bool MayRun(StepDefinition step)
    {
        ArgumentNullException.ThrowIfNull(step);
        bool terms = !string.IsNullOrEmpty(step.TermsId);
        if (terms)
        {
            bool acceptedThisStep = string.Equals(step.Id, acceptedTermsStepId, StringComparison.Ordinal);
            bool shownThisLicence = shownTermsIds is not null
                && shownTermsIds.Contains(step.TermsId!)
                && !string.IsNullOrWhiteSpace(RouteCatalogue.TermsTextFor(step.TermsId));
            if (!acceptedThisStep || !shownThisLicence)
            {
                StoppedForLicence = step;
                return false;
            }
        }
        service.RecordConsent(sessionId, routeId, step.Id, step.TechnicalCommand, terms ? AcceptCopyId : null, terms, shownTermsIds);
        return true;
    }
}
