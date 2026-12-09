using CfdWorkbench.Analysis.SolverSetup;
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
    DistroNotWsl2
}

/// <summary>What the factory decided: a substrate for one run, or the refusal that says why not.</summary>
public sealed record CfdSubstrateChoice(ICfdRunSubstrate? Substrate, string Distro, CfdSubstrateRefusal? Refusal)
{
    public bool Qualified => Substrate is not null && Refusal is null;
}

/// <summary>Builds the substrate a Run uses (FR-009). Production reads Solver setup's facts; checks inject a stub.</summary>
public interface ICfdRunSubstrateFactory
{
    /// <summary>Why a Run would be refused now, or null when the distro qualifies. Builds nothing.</summary>
    CfdSubstrateRefusal? Qualify();

    /// <summary>Decides from Solver setup's facts and, when the distro qualifies, builds a substrate for one run.</summary>
    CfdSubstrateChoice Create();
}

/// <summary>
/// The qualification rule (owner request req-01M9DYG47VC1VSVH5P00RXZ8GW, fallback (a)): on Windows, the latest Solver setup
/// survey lists the distro as a WSL 2 distro. The build itself is proved at the solve: the pipeline checks the solver's master
/// banner against <see cref="CfdCaseModels.OpenFoamPin"/> and fails closed on any other build. Pure.
/// </summary>
public static class CfdSubstrateQualification
{
    public static CfdSubstrateRefusal? Qualify(bool isWindows, HostSurveyFact? survey, string distro)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(distro);
        if (!isWindows) return CfdSubstrateRefusal.NotWindows;
        if (survey is null) return CfdSubstrateRefusal.NotSurveyed;
        if (survey.WslAvailable != true) return CfdSubstrateRefusal.WslUnavailable;
        var found = survey.WslDistros.FirstOrDefault(d => string.Equals(d.Name, distro, StringComparison.OrdinalIgnoreCase));
        if (found is null) return CfdSubstrateRefusal.DistroMissing;
        return found.Version == 2 ? null : CfdSubstrateRefusal.DistroNotWsl2;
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
    private readonly string runsRoot;
    private readonly string distro;
    private readonly TimeProvider clock;

    public LocalCfdRunSubstrateFactory(SetupFactStore? store = null, string? runsRoot = null, string? distro = null, TimeProvider? clock = null)
    {
        this.store = store ?? new SetupFactStore();
        this.runsRoot = runsRoot ?? DefaultRunsRoot();
        this.distro = distro ?? LocalCfdRunSubstrate.DefaultDistro;
        this.clock = clock ?? TimeProvider.System;
    }

    /// <summary>Where Desktop runs stage their cases: <c>%LOCALAPPDATA%\CFD Workbench\cfd-runs</c>, beside Solver setup's store.</summary>
    public static string DefaultRunsRoot() =>
        Path.Combine(Path.GetDirectoryName(SetupFactStore.DefaultStoreDirectory())!, "cfd-runs");

    public CfdSubstrateRefusal? Qualify() =>
        CfdSubstrateQualification.Qualify(OperatingSystem.IsWindows(), CfdSubstrateQualification.LatestSurvey(store.ReadAll()), distro);

    public CfdSubstrateChoice Create()
    {
        var refusal = Qualify();
        if (refusal is not null) return new CfdSubstrateChoice(null, distro, refusal);

        // simplify: one folder per Run, so a second Run of the same case never meets SETUP-RUN-EXISTS (the case folder is keyed by
        // the case key). Ceiling: disk use grows with every run. Upgrade trigger: a retention rule for old run folders (W6 follow-up).
        string root = Path.Combine(runsRoot, string.Concat(
            clock.GetUtcNow().UtcDateTime.ToString("yyyyMMdd'T'HHmmss'Z'", System.Globalization.CultureInfo.InvariantCulture),
            "-", Guid.NewGuid().ToString("N")[..8]));
        return new CfdSubstrateChoice(new LocalCfdRunSubstrate(root, activationPathOrDistro: distro), distro, null);
    }
}
