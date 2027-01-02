using CfdWorkbench.Analysis.SolverSetup;
using CfdWorkbench.Core;
using CfdWorkbench.Core.SolverSetup;

namespace CfdWorkbench.Analysis.CfdRun;

/// <summary>Why Run cannot build the production substrate on this host. Each value maps to plain-words copy in the Run area.</summary>
public enum CfdSubstrateRefusal
{
    /// <summary>The host is not Windows; the only backend is OpenFOAM in WSL2 (ADR-0014, Ruling 310 D1).</summary>
    NotWindows,

    /// <summary>Solver setup has no survey of this computer yet.</summary>
    NotSurveyed,

    /// <summary>The latest survey found no working WSL.</summary>
    WslUnavailable,

    /// <summary>The latest survey did not find the qualified distro.</summary>
    DistroMissing,

    /// <summary>The distro is there but runs under WSL 1.</summary>
    DistroNotWsl2,

    /// <summary>The solver was tested in a Linux that is not the one there now, or nobody can tell which is.</summary>
    NotAsTested
}

/// <summary>
/// What the factory decided: a substrate for one run, or the refusal that says why not. <paramref name="RetentionNote"/> is the
/// line to show when starting this run freed disk space (COPY-1141), null when it freed none.
/// </summary>
public sealed record CfdSubstrateChoice(ICfdRunSubstrate? Substrate, string Distro, CfdSubstrateRefusal? Refusal, string? RetentionNote = null)
{
    public bool Qualified => Substrate is not null && Refusal is null;
}

/// <summary>Builds the substrate a Run uses (FR-009). Production reads Solver setup's facts; checks inject a stub.</summary>
public interface ICfdRunSubstrateFactory
{
    /// <summary>Why a Run would be refused now, or null when the distro qualifies. Builds nothing.</summary>
    CfdSubstrateRefusal? Qualify();

    /// <summary>Decides from Solver setup's facts and, when the distro qualifies, builds a substrate for one run. Throws a
    /// <see cref="ContractError"/> (<see cref="RunSetupRefusals.RunsFolderCode"/>) whose reason names the character and the folder when
    /// the runs folder holds a character OpenFOAM cannot read (Ruling 344), before anything is trimmed or staged.</summary>
    CfdSubstrateChoice Create();
}

/// <summary>
/// The qualification rule (owner request req-01M9DYG47VC1VSVH5P00RXZ8GW, fallback (a)): on Windows, the latest Solver setup
/// survey lists the distro as a WSL 2 distro. The build itself is proved at the solve: the pipeline checks the solver's master
/// banner against <see cref="CfdCaseModels.OpenFoamPin"/> and fails closed on any other build. Pure.
/// </summary>
public static class CfdSubstrateQualification
{
    /// <summary>
    /// The distro a run uses when none is named (Ruling 339, OQ-3): by <see cref="RouteCatalogue.PickWslDistro"/> over the survey's
    /// distros, so the neutral name comes first and a hand-installed <c>-arm64</c> distro keeps qualifying; with no survey, the
    /// name the setup imports.
    /// </summary>
    public static string RunDistro(HostSurveyFact? survey) =>
        survey is null ? RouteCatalogue.WslDistroName : RouteCatalogue.PickWslDistro(survey.WslDistros);

    /// <summary>The run distro from Solver setup's newest stored survey. Reads the store; changes nothing.</summary>
    public static string SetupDistro(SetupFactStore store)
    {
        ArgumentNullException.ThrowIfNull(store);
        return RunDistro(LatestSurvey(store.ReadAll()));
    }

    /// <summary>The rule for a run that names no distro: the survey's picked distro must qualify.</summary>
    public static CfdSubstrateRefusal? Qualify(bool isWindows, HostSurveyFact? survey) => Qualify(isWindows, survey, RunDistro(survey));

    public static CfdSubstrateRefusal? Qualify(bool isWindows, HostSurveyFact? survey, string distro)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(distro);
        if (!isWindows) return CfdSubstrateRefusal.NotWindows;
        if (survey is null) return CfdSubstrateRefusal.NotSurveyed;
        if (survey.WslAvailable != true) return CfdSubstrateRefusal.WslUnavailable;
        var found = survey.WslDistros.FirstOrDefault(d => string.Equals(d.Name, distro, StringComparison.OrdinalIgnoreCase));
        if (found is null) return CfdSubstrateRefusal.DistroMissing;
        return found.Version >= 2 ? null : CfdSubstrateRefusal.DistroNotWsl2;
    }

    /// <summary>The newest survey fact, or null when Solver setup has not surveyed this computer.</summary>
    public static HostSurveyFact? LatestSurvey(IReadOnlyList<SetupFactEnvelope> facts)
    {
        ArgumentNullException.ThrowIfNull(facts);
        for (int i = facts.Count - 1; i >= 0; i--)
        {
            if (facts[i].Kind == SetupFactEnvelope.KindSurvey && facts[i].Survey is { } survey)
                return survey;
        }
        return null;
    }
}

/// <summary>
/// The production factory: Solver setup's fact store decides (<see cref="CfdSubstrateQualification"/>), and a qualified host gets
/// a <see cref="LocalCfdRunSubstrate"/> in the qualified distro, staged under the user's local app data.
/// </summary>
public sealed class LocalCfdRunSubstrateFactory : ICfdRunSubstrateFactory
{
    private readonly SetupFactStore store;
    private readonly string? namedRunsRoot;
    private readonly RunsFolderSetting runsFolder;
    private readonly string? namedDistro;
    private readonly TimeProvider clock;
    private readonly CfdRetentionPolicy retention;
    private readonly ReadRegistration registration;

    /// <param name="runsRoot">Where run folders go. Retention deletes under it, so a check always passes a temporary root. Null: the
    /// product runs root, read from <paramref name="runsFolder"/> at each run's start (FR-117).</param>
    /// <param name="distro">A distro to use; null takes the one the survey picks (<see cref="CfdSubstrateQualification.RunDistro"/>).</param>
    /// <param name="runsFolder">The remembered runs-folder choice; null takes the product's (<see cref="RunsFolderSetting.Product"/>).</param>
    public LocalCfdRunSubstrateFactory(SetupFactStore? store = null, string? runsRoot = null, string? distro = null, TimeProvider? clock = null,
        CfdRetentionPolicy? retention = null, RunsFolderSetting? runsFolder = null, ReadRegistration? registration = null)
    {
        this.registration = registration ?? (linux =>
            SolverSetupService.NewProductActions(SetupExecutorOptions.Product()) is { } actions
                ? SetupExecutor.ReadingFrom(actions)(linux)
                : new RegistrationNow(false, null));
        this.retention = retention ?? new CfdRetentionPolicy();
        this.store = store ?? new SetupFactStore();
        namedRunsRoot = runsRoot;
        this.runsFolder = runsFolder ?? RunsFolderSetting.Product();
        namedDistro = distro;
        this.clock = clock ?? TimeProvider.System;
    }

    /// <summary>Where this factory's next run goes: the root it was given, else the folder chosen in the app, else the default.</summary>
    public string RunsRoot => namedRunsRoot ?? runsFolder.Read().Folder;

    /// <summary>The product runs root now: the folder chosen in the app (FR-117), else <see cref="DefaultRunsRoot"/>.</summary>
    public static string ProductRunsRoot() => RunsFolderSetting.Product().Read().Folder;

    /// <summary>The distro this run would use and whether it qualifies, from one read of the store.</summary>
    private (CfdSubstrateRefusal? Refusal, string Distro) Decide()
    {
        var facts = store.ReadAll();
        var survey = CfdSubstrateQualification.LatestSurvey(facts);
        string distro = namedDistro ?? CfdSubstrateQualification.RunDistro(survey);
        var refusal = CfdSubstrateQualification.Qualify(OperatingSystem.IsWindows(), survey, distro);
        // A test on record stands only for the very Linux it ran in, read at this moment (Ruling 450).
        if (refusal is null && StepSelector.JudgeStoredTest(facts, registration) != StoredTest.Stands)
            refusal = CfdSubstrateRefusal.NotAsTested;
        return (refusal, distro);
    }

    /// <summary>Where Desktop runs stage their cases: <c>%LOCALAPPDATA%\CFD Workbench\cfd-runs</c>, beside Solver setup's store.</summary>
    public static string DefaultRunsRoot() =>
        Path.Combine(Path.GetDirectoryName(SetupFactStore.DefaultStoreDirectory())!, "cfd-runs");

    public CfdSubstrateRefusal? Qualify() => Decide().Refusal;

    /// <summary>The one-line record, in a run's folder, of the earlier runs its start trimmed (Ruling 338).</summary>
    public const string RetentionNoteFile = "retention-note.txt";

    public CfdSubstrateChoice Create()
    {
        var (refusal, distro) = Decide();
        if (refusal is not null) return new CfdSubstrateChoice(null, distro, refusal);
        // One read of the root for this run: a folder chosen in the app is the product's root, retention included (Ruling 344 item 5).
        bool isChosen = false;
        string runsRoot;
        if (namedRunsRoot is not null)
        {
            runsRoot = namedRunsRoot;
        }
        else
        {
            var state = runsFolder.Read();
            runsRoot = state.Folder;
            isChosen = !state.IsDefault;
        }
        // Before retention: a root the solver cannot read or expand is not one to trim either (Ruling 344, FR-126).
        if (RunSetupRefusals.CheckRunsFolder(runsRoot, RunsFolderChoice.ProductRoot) is { } badFolder)
            throw new ContractError(badFolder.Code, badFolder.Message);
        // FR-128: a chosen runs folder that disappeared from disk is refused by name before retention or staging.
        if (isChosen && RunSetupRefusals.MissingChosenRunsFolderRefusal(runsRoot) is { } missing)
            throw new ContractError(missing.Code, missing.Message);

        // One folder per Run, so a second Run of the same case never meets SETUP-RUN-EXISTS (the case folder is keyed by the case
        // key). The disk grows with every run, so the start of a run trims earlier runs by the retention rule (Ruling 333 D6).
        var trimmed = TrimEarlierRuns(runsRoot);
        string root = Path.Combine(runsRoot, string.Concat(
            clock.GetUtcNow().UtcDateTime.ToString("yyyyMMdd'T'HHmmss'Z'", System.Globalization.CultureInfo.InvariantCulture),
            "-", Guid.NewGuid().ToString("N")[..8]));
        if (trimmed is { Statement: { } statement }) RecordTrims(root, trimmed.Trimmed, statement);
        return new CfdSubstrateChoice(new LocalCfdRunSubstrate(root, activationPathOrDistro: distro, runsRoot: runsRoot), distro, null, trimmed?.Statement);
    }

    /// <summary>
    /// Applies the retention rule to the runs root before a new run starts. A folder that cannot be read or removed never stops
    /// the run: the rule then trims less and says nothing.
    /// </summary>
    private CfdRetentionReport? TrimEarlierRuns(string runsRoot)
    {
        try { return CfdRunRetention.Apply(runsRoot, retention, clock.GetUtcNow()); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>The record of what a run's start trimmed: beside its folder in the runs root, named for it (Ruling 338).</summary>
    public static string RetentionNotePath(string runFolder) => runFolder + "-" + RetentionNoteFile;

    /// <summary>
    /// Writes one line beside the new run's folder: when, the folders trimmed and the statement the stream shows, so the deletion
    /// leaves a record (Ruling 338). Every surface that starts a run comes through here (Studio, the Run area, the guided check).
    /// Beside, not inside: a folder made before its case stages would count among the newest runs the second pass never trims
    /// (Ruling 335's floor), so a run that never staged would leave an older run unprotected. Retention never touches a file.
    /// </summary>
    private void RecordTrims(string runFolder, IReadOnlyList<CfdRunTrim> trims, string statement)
    {
        string line = string.Create(System.Globalization.CultureInfo.InvariantCulture,
            $"{clock.GetUtcNow().UtcDateTime:yyyy-MM-dd'T'HH:mm:ss'Z'} trimmed {string.Join(", ", trims.Select(t => t.Folder))}: {statement}");
        // assume: a record that cannot be written never stops the run (the stream still states the trim); confirm: Owner at the join;
        // if false, Create returns a refusal here instead.
        try { File.WriteAllText(RetentionNotePath(runFolder), line + Environment.NewLine); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}
