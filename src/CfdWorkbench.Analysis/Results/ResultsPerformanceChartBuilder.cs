using System.Globalization;
using CfdWorkbench.Core;
using CfdWorkbench.Core.CfdRun;

namespace CfdWorkbench.Analysis.Results;

/// <summary>
/// Builds Velocity-vs-Total Lift &amp; Total Drag (<c>kg</c> / <c>lb</c>) dual-axis <see cref="SweepChartData"/>
/// with Angle-of-Attack (<c>α</c>) switching for Area 6 <c>ResultsWorkspaceView</c> and CFD Studio (Wave 6 #2).
/// Strictly isolates 3D CFD (<c>SourceKind == "cfd"</c>, excluding 2D section runs) from Local VLM/Estimator runs
/// (<c>SourceKind == "local"</c>) and never averages across tiers or distinct geometry surface hashes.
/// </summary>
public static class ResultsPerformanceChartBuilder
{
    public const string TierCfd3d = "cfd";
    public const string TierLocal = "local";
    private const string Su2Excluded = "SU2 excluded"; // COPY-2089
    private const string Su2Only = "SU2 excluded from the OpenFOAM curve. " + CfdRunStateMachine.Su2ResultLimits; // COPY-2090

    public static SweepChartData BuildForSession(
        AuthoringSession session,
        string sourceKind,
        UnitPreferences unitPreferences,
        double? selectedAlphaDeg = null,
        string? surfaceHashFilter = null)
    {
        ArgumentNullException.ThrowIfNull(session);
        var snapshot = session.Snapshot();
        string targetSurface = string.IsNullOrWhiteSpace(surfaceHashFilter) ? snapshot.SurfaceHash : surfaceHashFilter;

        if (string.Equals(sourceKind, TierCfd3d, StringComparison.OrdinalIgnoreCase))
        {
            return BuildFromCfdLedger(session, targetSurface, snapshot.SurfaceHash, unitPreferences, selectedAlphaDeg);
        }
        return BuildFromLocalLedger(session, targetSurface, snapshot.SurfaceHash, unitPreferences, selectedAlphaDeg);
    }

    public static SweepChartData BuildFromUnifiedSamples(
        IReadOnlyList<UnifiedResultSample> samples,
        string sourceKind,
        double referenceAreaSquareMeters,
        WaterRecord water,
        UnitPreferences unitPreferences,
        double? selectedAlphaDeg = null,
        string? surfaceHashFilter = null)
    {
        ArgumentNullException.ThrowIfNull(samples);
        ArgumentNullException.ThrowIfNull(water);

        string wantedKind = string.Equals(sourceKind, TierCfd3d, StringComparison.OrdinalIgnoreCase) ? TierCfd3d : TierLocal;
        var matching = samples
            .Where(s => string.Equals(s.SourceKind, wantedKind, StringComparison.OrdinalIgnoreCase))
            .ToList();
        bool excludedSu2 = wantedKind == TierCfd3d && matching.RemoveAll(s => s.IsSu2) > 0;

        if (matching.Count == 0)
        {
            return EmptyChart(
                wantedKind == TierCfd3d ? "OpenFOAM 3D RANS" : Labels.VlmChip,
                unitPreferences,
                excludedSu2 ? Su2Only : wantedKind == TierCfd3d
                    ? "No 3D CFD runs recorded yet. Queue a velocity sweep in Run or Studio to plot 3D RANS Lift & Drag curves."
                    : "No local runs recorded yet. Run an experiment sweep or Evaluate to plot Lift & Drag curves.");
        }

        string effectiveSurface = !string.IsNullOrWhiteSpace(surfaceHashFilter) && matching.Any(m => m.SurfaceHash == surfaceHashFilter)
            ? surfaceHashFilter!
            : matching[^1].SurfaceHash;

        var forSurface = matching.Where(m => m.SurfaceHash == effectiveSurface).ToList();
        double sRef = referenceAreaSquareMeters > 1e-6 ? referenceAreaSquareMeters : 0.085;
        double cRef = Math.Sqrt(sRef / 9.0);

        var rows = new List<SweepCaseRow>(forSurface.Count);
        for (int i = 0; i < forSurface.Count; i++)
        {
            var s = forSurface[i];
            var op = OperatingPoints.Custom(Math.Max(0.01, s.SpeedMs), s.AlphaDeg, null);
            var cond = OperatingPoints.Derive(op, water, cRef);
            double qS = 0.5 * water.Rho * s.SpeedMs * s.SpeedMs * sRef;

            if (!s.Admitted || s.Cl is null)
            {
                rows.Add(new SweepCaseRow(
                    CaseIndex: i,
                    CaseKey: s.RunId,
                    Label: $"{s.Tier} · α {s.AlphaDeg.ToString("0.#", CultureInfo.InvariantCulture)}°",
                    SpeedMetersPerSecond: s.SpeedMs,
                    HRefMeters: null,
                    AlphaDeg: s.AlphaDeg,
                    TargetLoadN: null,
                    State: SweepAttemptState.Failed,
                    AttemptCount: 1,
                    RunId: s.RunId,
                    RunKey: s.RunId,
                    FailureCode: s.StatusLabel,
                    FailureReason: s.EvidenceLabel,
                    IsGap: true,
                    Freshness: SweepCaseFreshness.NotComputed,
                    FreshnessText: s.StatusLabel,
                    Conditions: cond,
                    Cl: null, Cdi: null, CdWingNcrit2: null, CdWingNcrit4: null,
                    LdWingNcrit2: null, LdWingNcrit4: null, Cm: null,
                    CmUnavailableReason: null, DragUnavailableReason: s.StatusLabel,
                    OswaldE: null, LiftN: null, InducedDragN: null, WingDragNcrit2N: null, WingDragNcrit4N: null,
                    EnvelopeVerdict: s.StatusLabel));
                continue;
            }

            double liftN = s.Cl.Value * qS;
            double? dragN = s.Cd is { } cd && double.IsFinite(cd) ? cd * qS : null;
            double? ld = dragN is > 1e-6 ? liftN / dragN.Value : null;

            rows.Add(new SweepCaseRow(
                CaseIndex: i,
                CaseKey: s.RunId,
                Label: $"{s.Tier} · α {s.AlphaDeg.ToString("0.#", CultureInfo.InvariantCulture)}°" + s.Qualification,
                SpeedMetersPerSecond: s.SpeedMs,
                HRefMeters: null,
                AlphaDeg: s.AlphaDeg,
                TargetLoadN: null,
                State: SweepAttemptState.Completed,
                AttemptCount: 1,
                RunId: s.RunId,
                RunKey: s.RunId,
                FailureCode: null,
                FailureReason: null,
                IsGap: false,
                Freshness: SweepCaseFreshness.Current,
                FreshnessText: "Current",
                Conditions: cond,
                Cl: s.Cl,
                Cdi: null,
                CdWingNcrit2: s.Cd,
                CdWingNcrit4: s.Cd,
                LdWingNcrit2: ld,
                LdWingNcrit4: ld,
                Cm: s.Cm,
                CmUnavailableReason: null,
                DragUnavailableReason: dragN is null ? s.DragNotAssessed ?? "Drag coefficient not recorded" : null,
                OswaldE: null,
                LiftN: liftN,
                InducedDragN: null,
                WingDragNcrit2N: dragN,
                WingDragNcrit4N: dragN,
                EnvelopeVerdict: s.EvidenceLabel)
            {
                Qualification = s.Qualification
            });
        }

        var availableAlphas = rows
            .Where(r => r.AlphaDeg is { } a && double.IsFinite(a))
            .Select(r => Math.Round(r.AlphaDeg!.Value, 4))
            .Distinct()
            .OrderBy(a => a)
            .ToArray();

        string badge = wantedKind == TierCfd3d
            ? forSurface[^1].MethodTierAndVersion
            : Labels.VlmChip;
        if (excludedSu2) badge += " · " + Su2Excluded;

        return SweepProjection.BuildLiftAndDragChart(
            rows,
            SweepXAxis.Speed,
            unitPreferences,
            isEstimator: false,
            availableAlphas: availableAlphas,
            requestedAlphaDeg: selectedAlphaDeg,
            goalNote: Labels.CompareFootnote,
            sourceTierBadge: badge);
    }

    private static SweepChartData BuildFromCfdLedger(
        AuthoringSession session,
        string preferredSurfaceHash,
        string currentSurfaceHash,
        UnitPreferences unitPreferences,
        double? selectedAlphaDeg)
    {
        var cfdLedger = session.ReadCfdLedger();
        // Exclude 2D section runs (run.Section != null): total wing Lift & Drag require 3D wing runs.
        var wingRuns = cfdLedger.Runs
            .Where(r => r.Run.Section is null)
            .ToList();
        // Before surface selection and deduplication, so a newer SU2 point cannot displace OpenFOAM.
        bool excludedSu2 = wingRuns.RemoveAll(r => r.Run.IsSu2) > 0;

        if (wingRuns.Count == 0)
        {
            return EmptyChart(
                "OpenFOAM 3D RANS",
                unitPreferences,
                excludedSu2 ? Su2Only : "No 3D OpenFOAM wing runs recorded yet. Run a 3D CFD velocity sweep to plot Total Lift & Drag across speed.");
        }

        string chosenSurface = wingRuns.Any(r => r.Run.Inputs.SurfaceHash == preferredSurfaceHash)
            ? preferredSurfaceHash
            : wingRuns[^1].Run.Inputs.SurfaceHash;

        // Deduplicate by (AlphaDeg, Speed) keeping latest run on the chosen surface hash.
        var grouped = wingRuns
            .Where(r => r.Run.Inputs.SurfaceHash == chosenSurface)
            .GroupBy(r => (Alpha: Math.Round(r.Run.Op.AlphaDeg, 3), Speed: Math.Round(r.Run.Op.Speed, 4)))
            .Select(g => g.Last())
            .OrderBy(r => r.Run.Op.AlphaDeg)
            .ThenBy(r => r.Run.Op.Speed)
            .ToList();

        var rows = new List<SweepCaseRow>(grouped.Count);
        for (int i = 0; i < grouped.Count; i++)
        {
            var stored = grouped[i];
            var run = stored.Run;
            bool intact = stored.Integrity == CfdRecordIntegrity.Intact;
            bool admitted = intact &&
                            run.CurrentState is CfdRunState.Completed or CfdRunState.CompletedResidualNotMet &&
                            run.ResidualSummary is not null;

            double cRef = run.Reference.CRef > 0 ? run.Reference.CRef : 0.10;
            var cond = OperatingPoints.Derive(run.Op, run.Water, cRef);
            SweepCaseFreshness freshness = chosenSurface == currentSurfaceHash ? SweepCaseFreshness.Current : SweepCaseFreshness.Historical;
            string freshnessText = freshness == SweepCaseFreshness.Current ? "Current" : "Historical — geometry changed";

            if (!admitted)
            {
                string reason = !intact ? Labels.CfdPayloadFailed : CfdRun.CfdRunProjection.StateDisplay(run);
                rows.Add(new SweepCaseRow(
                    CaseIndex: i,
                    CaseKey: run.RunKey,
                    Label: $"CFD {run.RunId[..Math.Min(8, run.RunId.Length)]}",
                    SpeedMetersPerSecond: run.Op.Speed,
                    HRefMeters: run.Op.HRef,
                    AlphaDeg: run.Op.AlphaDeg,
                    TargetLoadN: null,
                    State: run.CurrentState == CfdRunState.Cancelled ? SweepAttemptState.Cancelled : SweepAttemptState.Failed,
                    AttemptCount: 1,
                    RunId: run.RunId,
                    RunKey: run.RunKey,
                    FailureCode: run.CurrentState.ToString(),
                    FailureReason: reason,
                    IsGap: true,
                    Freshness: SweepCaseFreshness.NotComputed,
                    FreshnessText: reason,
                    Conditions: cond,
                    Cl: null, Cdi: null, CdWingNcrit2: null, CdWingNcrit4: null,
                    LdWingNcrit2: null, LdWingNcrit4: null, Cm: null,
                    CmUnavailableReason: null, DragUnavailableReason: reason,
                    OswaldE: null, LiftN: null, InducedDragN: null, WingDragNcrit2N: null, WingDragNcrit4N: null,
                    EnvelopeVerdict: reason));
                continue;
            }

            var rs = run.ResidualSummary!;
            double qS = 0.5 * run.Water.Rho * run.Op.Speed * run.Op.Speed * run.Reference.SRef;
            double liftN = rs.ClWindowMean * qS;
            double dragN = rs.CdWindowMean * qS;
            double? ld = Math.Abs(dragN) > 1e-9 ? liftN / dragN : null;

            rows.Add(new SweepCaseRow(
                CaseIndex: i,
                CaseKey: run.RunKey,
                Label: $"3D RANS · α {run.Op.AlphaDeg.ToString("0.#", CultureInfo.InvariantCulture)}°" + MeshCardCopy.Clause(run),
                SpeedMetersPerSecond: run.Op.Speed,
                HRefMeters: run.Op.HRef,
                AlphaDeg: run.Op.AlphaDeg,
                TargetLoadN: null,
                State: SweepAttemptState.Completed,
                AttemptCount: 1,
                RunId: run.RunId,
                RunKey: run.RunKey,
                FailureCode: null,
                FailureReason: null,
                IsGap: false,
                Freshness: freshness,
                FreshnessText: freshnessText,
                Conditions: cond,
                Cl: rs.ClWindowMean,
                Cdi: null,
                CdWingNcrit2: rs.CdWindowMean,
                CdWingNcrit4: rs.CdWindowMean,
                LdWingNcrit2: ld,
                LdWingNcrit4: ld,
                Cm: rs.CmWindowMean,
                CmUnavailableReason: null,
                DragUnavailableReason: null,
                OswaldE: null,
                LiftN: liftN,
                InducedDragN: null,
                WingDragNcrit2N: dragN,
                WingDragNcrit4N: dragN,
                EnvelopeVerdict: $"{run.BackendPin.Backend} {run.BackendPin.Version}" + MeshCardCopy.Clause(run))
            {
                Qualification = MeshCardCopy.Clause(run)
            });
        }

        var availableAlphas = rows
            .Where(r => r.AlphaDeg is { } a && double.IsFinite(a))
            .Select(r => Math.Round(r.AlphaDeg!.Value, 4))
            .Distinct()
            .OrderBy(a => a)
            .ToArray();

        var latestPin = grouped[^1].Run.BackendPin;
        string badge = $"{latestPin.Backend} {latestPin.Version} · 3D RANS";
        if (chosenSurface != currentSurfaceHash)
            badge += " (Historical revision)";
        if (excludedSu2) badge += " · " + Su2Excluded;

        return SweepProjection.BuildLiftAndDragChart(
            rows,
            SweepXAxis.Speed,
            unitPreferences,
            isEstimator: false,
            availableAlphas: availableAlphas,
            requestedAlphaDeg: selectedAlphaDeg,
            goalNote: Labels.CompareFootnote,
            sourceTierBadge: badge);
    }

    private static SweepChartData BuildFromLocalLedger(
        AuthoringSession session,
        string preferredSurfaceHash,
        string currentSurfaceHash,
        UnitPreferences unitPreferences,
        double? selectedAlphaDeg)
    {
        var runLedger = session.ReadRuns();
        var vlmRuns = runLedger.Runs.Where(r => r.Run.Tier == "vlm-strip").ToList();
        var pool = vlmRuns.Count > 0 ? vlmRuns : runLedger.Runs.ToList();
        if (pool.Count == 0)
        {
            return EmptyChart(
                Labels.VlmChip,
                unitPreferences,
                "No local solve runs recorded yet. Run an Experiment sweep or Evaluate in Analysis to plot Lift & Drag curves.");
        }

        string chosenSurface = pool.Any(r => r.Run.Inputs.SurfaceHash == preferredSurfaceHash)
            ? preferredSurfaceHash
            : pool[^1].Run.Inputs.SurfaceHash;

        bool isEstimator = pool[^1].Run.Tier == WingEstimator.TierId;
        var grouped = pool
            .Where(r => r.Run.Inputs.SurfaceHash == chosenSurface)
            .GroupBy(r => (Alpha: Math.Round(r.Run.Op.AlphaDeg, 3), Speed: Math.Round(r.Run.Op.Speed, 4)))
            .Select(g => g.Last())
            .OrderBy(r => r.Run.Op.AlphaDeg)
            .ThenBy(r => r.Run.Op.Speed)
            .ToList();

        var rows = new List<SweepCaseRow>(grouped.Count);
        for (int i = 0; i < grouped.Count; i++)
        {
            var stored = grouped[i];
            var run = stored.Run;
            var cond = OperatingPoints.Derive(run.Op, run.Water, run.Reference.CRef);
            bool intact = stored.Integrity == RunIntegrity.Intact;
            if (!intact || run.Outcome is RunOutcome.Failed)
            {
                string reason = !intact ? Labels.PayloadFailed : ((RunOutcome.Failed)run.Outcome).Reason;
                string code = !intact ? "DOC-INTEGRITY" : ((RunOutcome.Failed)run.Outcome).Code;
                rows.Add(new SweepCaseRow(
                    CaseIndex: i,
                    CaseKey: run.RunKey,
                    Label: $"Local · α {run.Op.AlphaDeg.ToString("0.#", CultureInfo.InvariantCulture)}°",
                    SpeedMetersPerSecond: run.Op.Speed,
                    HRefMeters: run.Op.HRef,
                    AlphaDeg: run.Op.AlphaDeg,
                    TargetLoadN: null,
                    State: SweepAttemptState.Failed,
                    AttemptCount: 1,
                    RunId: run.RunId,
                    RunKey: run.RunKey,
                    FailureCode: code,
                    FailureReason: reason,
                    IsGap: true,
                    Freshness: SweepCaseFreshness.NotComputed,
                    FreshnessText: reason,
                    Conditions: cond,
                    Cl: null, Cdi: null, CdWingNcrit2: null, CdWingNcrit4: null,
                    LdWingNcrit2: null, LdWingNcrit4: null, Cm: null,
                    CmUnavailableReason: null, DragUnavailableReason: reason,
                    OswaldE: null, LiftN: null, InducedDragN: null, WingDragNcrit2N: null, WingDragNcrit4N: null,
                    EnvelopeVerdict: reason));
                continue;
            }

            double qS = 0.5 * run.Water.Rho * run.Op.Speed * run.Op.Speed * run.Reference.SRef;
            double? cl = null, cdi = null, liftN = null, inducedDragN = null, wd2 = null, wd4 = null;
            if (run.Tier == WingEstimator.TierId)
            {
                byte[]? src = session.AcceptedSourceOf(run.Inputs.AcceptedId);
                if (src is not null && qS > 0)
                {
                    var est = WingEstimator.Derive(run, src);
                    cl = est.Cl;
                    cdi = est.Cdi;
                    liftN = cl * qS;
                    inducedDragN = cdi * qS;
                }
            }
            else
            {
                var coeffs = WingCoefficients.Of(run);
                cl = coeffs.Cl;
                cdi = coeffs.Cdi;
                double aRad = VortexLattice.ToRadians(run.Op.AlphaDeg);
                liftN = run.Strips.Sum(s => -s.Fx * Math.Sin(aRad) + s.Fz * Math.Cos(aRad));
                inducedDragN = Loads.InducedDrag(run).Value;
                wd2 = Loads.WingDrag(run, 2).Value;
                wd4 = Loads.WingDrag(run, 4).Value;
            }

            rows.Add(new SweepCaseRow(
                CaseIndex: i,
                CaseKey: run.RunKey,
                Label: $"Local · α {run.Op.AlphaDeg.ToString("0.#", CultureInfo.InvariantCulture)}°",
                SpeedMetersPerSecond: run.Op.Speed,
                HRefMeters: run.Op.HRef,
                AlphaDeg: run.Op.AlphaDeg,
                TargetLoadN: null,
                State: SweepAttemptState.Completed,
                AttemptCount: 1,
                RunId: run.RunId,
                RunKey: run.RunKey,
                FailureCode: null,
                FailureReason: null,
                IsGap: false,
                Freshness: chosenSurface == currentSurfaceHash ? SweepCaseFreshness.Current : SweepCaseFreshness.Historical,
                FreshnessText: chosenSurface == currentSurfaceHash ? "Current" : "Historical — geometry changed",
                Conditions: cond,
                Cl: cl,
                Cdi: cdi,
                CdWingNcrit2: wd2 is { } d2 && qS > 0 ? d2 / qS : null,
                CdWingNcrit4: wd4 is { } d4 && qS > 0 ? d4 / qS : null,
                LdWingNcrit2: wd2 is > 0 && liftN is { } l2 ? l2 / wd2.Value : null,
                LdWingNcrit4: wd4 is > 0 && liftN is { } l4 ? l4 / wd4.Value : null,
                Cm: WingCoefficients.PitchingMoment(run).Cm,
                CmUnavailableReason: null,
                DragUnavailableReason: run.Tier == WingEstimator.TierId ? Labels.SweepDragUnavailableEstimator : wd2 is null || wd4 is null ? Labels.DragNotAssessed(run.Strips) : null,
                OswaldE: null,
                LiftN: liftN,
                InducedDragN: inducedDragN,
                WingDragNcrit2N: wd2,
                WingDragNcrit4N: wd4,
                EnvelopeVerdict: isEstimator ? Labels.EstimatorNotValidated : Labels.Inside));
        }

        var availableAlphas = rows
            .Where(r => r.AlphaDeg is { } a && double.IsFinite(a))
            .Select(r => Math.Round(r.AlphaDeg!.Value, 4))
            .Distinct()
            .OrderBy(a => a)
            .ToArray();

        string badge = isEstimator ? Labels.EstimatorChip : Labels.VlmChip;
        if (chosenSurface != currentSurfaceHash)
            badge += " (Historical revision)";

        return SweepProjection.BuildLiftAndDragChart(
            rows,
            SweepXAxis.Speed,
            unitPreferences,
            isEstimator: isEstimator,
            availableAlphas: availableAlphas,
            requestedAlphaDeg: selectedAlphaDeg,
            goalNote: Labels.CompareFootnote,
            sourceTierBadge: badge);
    }

    private static SweepChartData EmptyChart(string tierBadge, UnitPreferences unitPreferences, string reason)
    {
        string speedUnit = Labels.SpeedUnit(unitPreferences);
        string forceUnit = Labels.ForceUnit(unitPreferences);
        return new SweepChartData(
            Metric: SweepCurveMetric.LiftAndDrag,
            XAxis: SweepXAxis.Speed,
            Title: "Total Lift & Drag vs Velocity",
            Subtitle: $"Left axis: Total Lift ({forceUnit}) · Right axis: Total Drag ({forceUnit}) · {tierBadge}",
            XAxisLabel: $"Velocity ({speedUnit})",
            YAxisLabel: $"Lift ({forceUnit})",
            UnavailableReason: reason,
            Series: [],
            TableRows: [],
            GoalBandNote: Labels.CompareFootnote)
        {
            SecondaryYAxisLabel = $"Drag ({forceUnit})",
            AvailableAlphasDeg = [],
            SelectedAlphaDeg = null,
            SourceTierBadge = tierBadge
        };
    }
}
