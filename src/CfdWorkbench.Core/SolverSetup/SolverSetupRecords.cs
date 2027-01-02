namespace CfdWorkbench.Core.SolverSetup;

public enum SetupOs { Windows, Other }

public enum SetupArch { X64, Arm64, Other }

public enum StepKind { Survey, Download, Verify, Place, OsHandoff, Run, Smoke, Undo }

/// <summary>A step attempt's outcome. <see cref="Skipped"/> means the step checked its own result first and found it done (Ruling 340).</summary>
public enum StepOutcome { Started, Succeeded, Failed, Declined, Refused, NeedsRestart, Interrupted, Skipped }

public enum BackendCheckKind { Identify, Smoke }

public enum SolverReadiness { NotSetUp, SettingUp, Ready, NotReady, Blocked, NeedsRestart, ExistingUnverified }

public enum SetupScreenKind
{
    RouteSelection,
    StepReady,
    WaitingForOs,
    NeedsRestart,
    Running,
    ExistingMatching,
    ExistingUnverified,
    FailedKnown,
    FailedUnknown,
    Ready,
    NoRoute
}

public enum OpenFoamApp
{
    FoamVersion,
    BlockMesh,
    IcoFoam,
    CheckMesh,
    SimpleFoam,
    PotentialFoam,
    PimpleFoam,
    DecomposePar,
    ReconstructPar,
    SnappyHexMesh,
    SurfaceFeatureEdges,
    CartesianMesh,
    Gmsh,
    GmshToFoam,
    /// <summary>Open MPI's launcher through the OpenFOAM wrapper: the structured case's parallel solve (FR-057).</summary>
    MpiRun
}

public enum AssistantVerdict { Shown, Withheld, Refused }

public sealed record RoutePin(
    string Id,
    string FileName,
    string Url,
    long SizeBytes,
    string Sha256,
    string? LicenseId = null,
    string? LicenseText = null,
    SetupArch? Arch = null);

public sealed record CauseEntry(
    string Code,
    string Summary,
    string NextStep,
    string? SuggestedStepId = null,
    string Label = "Inferred");

public sealed record StepDefinition(
    string Id,
    StepKind Kind,
    string Title,
    string PlainWhy,
    string PlainWhat,
    string TimeEstimate,
    string DownloadEstimate,
    bool NeedsAdmin,
    bool NeedsRestart,
    bool Reversible,
    string? UndoStepId,
    string DoneCheckId,
    string TechnicalCommand,
    string? TermsId,
    IReadOnlyList<string> CauseCodes);

public sealed record RouteDefinition(
    string Id,
    string Version,
    string DisplayName,
    string Reason,
    SetupOs Os,
    IReadOnlyList<SetupArch> SupportedArches,
    int MinOsBuild,
    string BackendName,
    string BackendVersion,
    long RequiredDiskBytes,
    string? ExpectedBuildId,
    string? SmokeScalarName,
    double? SmokeScalarReference,
    double? SmokeRelativeTolerance,
    IReadOnlyList<RoutePin> Pins,
    IReadOnlyList<StepDefinition> Steps,
    IReadOnlyList<string> UndoStepIds,
    IReadOnlyList<CauseEntry> Causes);

public sealed record FirmwareClickPath(
    string MakerKey,
    string DisplayMaker,
    string KeyPrompt,
    IReadOnlyList<string> Steps,
    string Label = "Flagged");

public sealed record ExistingInstallInfo(
    string Backend,
    string Version,
    string InstallRoot,
    string InstallIdentitySha256,
    bool MatchesPin,
    bool IsSupportedVersion);

/// <summary>One Linux as a look found it; <see cref="Registration"/> is WSL's id of it, null when it could not be read.</summary>
public sealed record WslDistroInfo(
    string Name,
    string State,
    int Version,
    bool IsDefault,
    string? Registration = null);

/// <summary>
/// Append-only Host survey fact (docs/design/guided-solver-setup.md §2). <paramref name="VirtualMachineService"/> says whether Windows'
/// virtual machine service, which WSL 2 runs on, is installed; <paramref name="BootId"/> is Windows' own number of this boot, which no
/// change of the clock moves; <paramref name="UptimeMs"/> is how long Windows has been running, which only a real restart brings back to
/// the start. All are null in a fact stored before they were recorded.
/// </summary>
public sealed record HostSurveyFact(
    string FactId,
    DateTimeOffset AtUtc,
    SetupOs Os,
    string OsName,
    int OsBuild,
    SetupArch Arch,
    long? FreeDiskBytes,
    bool? RebootPending,
    bool? VirtualizationFirmwareEnabled,
    bool? HypervisorPresent,
    bool? WslAvailable,
    int? WslDefaultVersion,
    IReadOnlyList<WslDistroInfo> WslDistros,
    IReadOnlyList<ExistingInstallInfo> ExistingInstalls,
    string? DeviceMaker,
    bool? ManagedDeviceHint,
    bool? ProxyDetected,
    long DurationMs,
    bool? VirtualMachineService = null,
    long? BootId = null,
    long? UptimeMs = null);

/// <summary>Append-only per-step Consent fact (A5.10, DR-SETUP-5).</summary>
public sealed record ConsentRecordFact(
    string ConsentId,
    DateTimeOffset AtUtc,
    string SessionId,
    string RouteId,
    string StepId,
    string TechnicalCommandShown,
    string? TermsCopyId,
    bool TermsAccepted);

/// <summary>
/// Append-only Environment step attempt fact (<c>environment.step</c>). <see cref="Target"/> names what the step acted on (the WSL
/// distro, or the cached file), so the executor can tell what setup made from what it found (Ruling 340); null on older facts.
/// <see cref="Message"/> is the plain outcome line the window and the console both show. <see cref="BootId"/> is the boot the step ran in.
/// <see cref="Mark"/> is the random id an import writes inside the Linux it makes, and <see cref="Registration"/> the id Windows gave that
/// Linux: only a Linux that has both now is setup's to change or remove. <see cref="RegistrationReadMs"/> is the time from the end of an
/// import to the end of the first read of that id, in which a replacement would go unseen (Ruling 450); null on every other step.
/// </summary>
public sealed record EnvironmentStepFact(
    string FactId,
    string SessionId,
    string RouteId,
    string RouteVersion,
    string StepId,
    string? ConsentId,
    DateTimeOffset StartedUtc,
    DateTimeOffset? EndedUtc,
    StepOutcome Outcome,
    string? CauseCode,
    int? ExitCode,
    bool ElevationUsed,
    long BytesDownloaded,
    string? OutputExcerptRedacted,
    long? DurationMs,
    string? Target = null,
    string? Message = null,
    long? BootId = null,
    string? Mark = null,
    string? Registration = null,
    long? RegistrationReadMs = null);

/// <summary>Append-only Install acceptance fact (Type-2 by install identity hash; DR-SEC-1 A).</summary>
public sealed record InstallAcceptanceFact(
    string FactId,
    DateTimeOffset AtUtc,
    string InstallIdentitySha256,
    string RouteId,
    string DisclosureCopyId);

/// <summary>
/// Append-only Backend check fact (identify or smoke; sole source of Ready, A3.1, SETUP-08). <see cref="Registration"/> is WSL's id of the
/// Linux it ran in; null outside WSL and in a fact stored before it was recorded.
/// </summary>
public sealed record BackendCheckFact(
    string FactId,
    DateTimeOffset AtUtc,
    string RouteId,
    string Backend,
    string Version,
    string InstallRoot,
    string InstallIdentitySha256,
    bool VerifiedInstall,
    BackendCheckKind Kind,
    bool Passed,
    string? BuildId,
    string? BannerStatus,
    string? SmokeScalarName,
    double? SmokeScalarValue,
    double? SmokeRelativeTolerance,
    bool OutputFilesPresent,
    long DurationMs,
    string? CauseCode,
    string? Registration = null);

/// <summary>Discriminated append-only setup fact envelope stored as one JSONL line.</summary>
public sealed record SetupFactEnvelope(
    string Kind,
    DateTimeOffset AtUtc,
    HostSurveyFact? Survey = null,
    ConsentRecordFact? Consent = null,
    EnvironmentStepFact? Step = null,
    InstallAcceptanceFact? Acceptance = null,
    BackendCheckFact? Check = null)
{
    public const string KindSurvey = "setup.survey";
    public const string KindConsent = "setup.consent";
    public const string KindStep = "environment.step";
    public const string KindAcceptance = "install.acceptance";
    public const string KindCheck = "backend.check";

    public static SetupFactEnvelope ForSurvey(HostSurveyFact fact) =>
        new(KindSurvey, fact.AtUtc, Survey: fact);

    public static SetupFactEnvelope ForConsent(ConsentRecordFact fact) =>
        new(KindConsent, fact.AtUtc, Consent: fact);

    public static SetupFactEnvelope ForStep(EnvironmentStepFact fact) =>
        new(KindStep, fact.EndedUtc ?? fact.StartedUtc, Step: fact);

    public static SetupFactEnvelope ForAcceptance(InstallAcceptanceFact fact) =>
        new(KindAcceptance, fact.AtUtc, Acceptance: fact);

    public static SetupFactEnvelope ForCheck(BackendCheckFact fact) =>
        new(KindCheck, fact.AtUtc, Check: fact);
}

/// <summary>Derived setup session state (never stored; resume = re-derivation, R5, SETUP-05).</summary>
public sealed record SetupSessionState(
    string? SessionId,
    string? RouteId,
    SetupScreenKind Screen,
    IReadOnlyList<string> AllowedNext,
    string? RailsNext,
    string? ActiveStepId,
    bool HasOpenAttempt,
    bool ResumedFromInterruption,
    bool Ready,
    bool VerifiedInstall,
    string? CauseCode,
    string? CauseSummary,
    string? NextStepText,
    int CompletedSteps,
    int TotalSteps,
    double? ProgressFraction,
    string? BlockerReason);

/// <summary>Derived solver readiness summary for StatusStrip and CLI parity.</summary>
public sealed record SolverStatusSummary(
    SolverReadiness Readiness,
    string StripLabel,
    string? Backend,
    string? Version,
    string? BuildId,
    bool VerifiedInstall,
    int? CurrentStepNumber,
    int? TotalSteps,
    double? ProgressFraction,
    DateTimeOffset? LastVerifiedUtc,
    long? LastSmokeDurationMs,
    string? Reason);
