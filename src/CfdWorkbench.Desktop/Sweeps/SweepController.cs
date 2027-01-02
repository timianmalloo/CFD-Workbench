using System.Globalization;
using CfdWorkbench.Analysis;
using CfdWorkbench.Analysis.Optimization;
using CfdWorkbench.Core;

namespace CfdWorkbench.Desktop.Sweeps;

public enum SweepSubTab { ExperimentSetup = 0, LocalRun = 1, Results = 2, Optimize = 3 }

/// <summary>
/// View-model/controller for Area 4 local-tier sweeps and multipoint optimization inside the Sweeps workspace segment (Ruling 271 DR-SWP-6, Wave 14).
/// Owns a dedicated <see cref="SweepService"/> and <see cref="OptimizationService"/> (never sharing interactive <see cref="AnalysisService"/>),
/// manages Experiment setup preview/validation, local Run execution/Cancel/Retry, Results synchronized selection, and Optimization Pareto/Candidate handoff.
/// </summary>
public sealed class SweepController
{
    private AuthoringSession session;
    private readonly IWingMethod method;
    private readonly IEvaluationBarrier? barrier;
    private readonly TimeProvider time;
    private readonly Action<string>? onOptimizationCandidateAccepted;
    private SweepService service;
    private OptimizationService optService;
    private CancellationTokenSource? activeCts;
    private CancellationTokenSource? activeOptCts;
    private readonly List<double> measuredCaseWallMs = [];
    private readonly FrameReads frameReads;

    public SweepController(AuthoringSession session, IWingMethod method, IEvaluationBarrier? barrier = null, TimeProvider? time = null,
        Action<string>? onOptimizationCandidateAccepted = null, FrameReads? frameReads = null)
    {
        this.session = session;
        this.frameReads = frameReads ?? new FrameReads();
        this.method = method;
        this.barrier = barrier;
        this.time = time ?? TimeProvider.System;
        this.onOptimizationCandidateAccepted = onOptimizationCandidateAccepted;
        service = new SweepService(session, method, barrier, this.time);
        optService = new OptimizationService(session, method, this.time);
        ApplyProjectWaterFromSession(force: true);
    }

    public event Action? Changed;

    public SweepSubTab ActiveSubTab { get; private set; } = SweepSubTab.ExperimentSetup;
    public bool HasDraft { get; private set; }
    public string SweepName { get; set; } = "Baseline local sweep";
    public string SourceKind { get; set; } = SweepRecords.SourceCartesian;
    public string Tier { get; set; } = SweepRecords.TierVlmStrip;
    public string SpeedsText { get; set; } = "10, 14, 18";
    public SweepSpeedUnit SpeedUnit { get; set; } = SweepSpeedUnit.Knots;
    public string AnglesText { get; set; } = "0, 2, 4, 6";
    private static readonly WaterSelection DefaultWaterSelection = new(
        WaterTable.At(OperatingPoints.DefaultTemperatureC, OperatingPoints.SaltSalinityGPerKg),
        WaterFieldSource.Default,
        WaterFieldSource.Default);
    private WaterSelection waterSelection = DefaultWaterSelection;
    private string waterTempText = "15";

    public bool SaltWater
    {
        get => waterSelection.Water.SalinityGPerKg > 0;
        set
        {
            if ((waterSelection.Water.SalinityGPerKg > 0) == value) return;
            double salinity = value ? OperatingPoints.SaltSalinityGPerKg : 0.0;
            waterSelection = new WaterSelection(
                WaterTable.At(waterSelection.Water.TemperatureC, salinity),
                WaterFieldSource.Typed,
                waterSelection.TemperatureSource);
        }
    }

    public string WaterTempText
    {
        get => waterTempText;
        set
        {
            if (string.Equals(waterTempText, value, StringComparison.Ordinal)) return;
            waterTempText = value;
            waterSelection = TryParseWaterTemperature(value, out double tempC)
                ? new WaterSelection(WaterTable.At(tempC, waterSelection.Water.SalinityGPerKg), waterSelection.SalinitySource, WaterFieldSource.Typed)
                : waterSelection with { TemperatureSource = WaterFieldSource.Typed };
        }
    }

    public WaterSelection WaterSelection => waterSelection;

    public string WaterSourceText
    {
        get
        {
            if (TryParseWaterTemperature(waterTempText, out double tempC))
                return Labels.WaterSource(waterSelection with { Water = WaterTable.At(tempC, waterSelection.Water.SalinityGPerKg) });
            return $"{Labels.WaterKindLabel(waterSelection.Water.SalinityGPerKg)} ({Labels.WaterFieldSourceLabel(waterSelection.SalinitySource)})";
        }
    }

    internal void SyncProjectWaterIfNotUserEdited() => ApplyProjectWaterFromSession(force: false);

    internal void SetWater(WaterSelection selection)
    {
        ArgumentNullException.ThrowIfNull(selection);
        waterSelection = selection;
        waterTempText = Labels.WaterTemperatureNumber(selection.Water.TemperatureC);
    }

    private void ApplyProjectWaterFromSession(bool force)
    {
        WaterSelection resolved;
        if (force)
        {
            resolved = OperatingPoints.ResolveProjectWater(session);
        }
        else
        {
            double? tempOverride = waterSelection.TemperatureSource == WaterFieldSource.Typed ? waterSelection.Water.TemperatureC : null;
            double? salinityOverride = waterSelection.SalinitySource == WaterFieldSource.Typed ? waterSelection.Water.SalinityGPerKg : null;
            resolved = OperatingPoints.ResolveProjectWater(session, tempOverride, salinityOverride);
        }
        waterSelection = resolved;
        if (force || resolved.TemperatureSource != WaterFieldSource.Typed)
            waterTempText = Labels.WaterTemperatureNumber(resolved.Water.TemperatureC);
    }

    private static bool TryParseWaterTemperature(string text, out double tempC) =>
        double.TryParse((text ?? "").Replace('−', '-'), NumberStyles.Float, CultureInfo.InvariantCulture, out tempC) &&
        double.IsFinite(tempC) &&
        tempC is >= OperatingPoints.TableMinTemperatureC and <= OperatingPoints.TableMaxTemperatureC;

    private WaterRecord? TryCurrentWater() =>
        TryParseWaterTemperature(waterTempText, out double tempC)
            ? WaterTable.At(tempC, waterSelection.Water.SalinityGPerKg)
            : null;
    public bool DepthSet { get; set; } = true;
    public string DepthText { get; set; } = "0.5";

    public SweepPreview? Preview { get; private set; }
    public string? ValidationError { get; private set; }
    public string? ValidationCode { get; private set; }
    public string? StalePreviewBanner { get; private set; }
    public string? LastBanner { get; private set; }

    public string? SelectedExperimentId { get; private set; }
    public int SelectedCaseIndex { get; private set; } = -1;
    public SweepCurveMetric ActiveMetric { get; set; } = SweepCurveMetric.LiftAndDrag;
    public SweepXAxis ActiveXAxis { get; set; } = SweepXAxis.Speed;
    public double? SelectedAlphaDeg { get; private set; }
    public bool ShowTableTwin { get; set; }
    public UnitPreferences UnitPreferences { get; private set; } = UnitPreferences.RiderDefault(Units.Metric);
    public Units DisplayUnits { get => UnitPreferences.System; set => SetDisplayUnits(value); }
    internal WorkbenchController? Workbench { get; private set; }

    public bool IsRunning { get; private set; }
    public int? ActiveRunningCaseIndex { get; private set; }
    public SweepProgress? LiveProgress { get; private set; }
    public string? NextSeriesId { get; private set; }
    public int NextVersion { get; private set; } = 1;
    public string? NextParentExperimentId { get; private set; }

    public GoalStateSweepSnapshot? GoalSnapshot
    {
        get
        {
            try { return session.CurrentGoalSweepSnapshot(); }
            catch (ContractError) { return null; }
        }
    }

    public IReadOnlyList<StoredSweepExperiment> Experiments
    {
        get
        {
            try { return frameReads.Read("read-experiments", session.ReadExperiments); }
            catch (ContractError) { return []; }
        }
    }

    public StoredSweepExperiment? SelectedExperiment
    {
        get
        {
            var list = Experiments;
            if (list.Count == 0) return null;
            if (SelectedExperimentId is not null)
            {
                var found = list.FirstOrDefault(e => e.Experiment.Id == SelectedExperimentId);
                if (found is not null) return found;
            }
            return list[^1];
        }
    }

    public string StatusStripText
    {
        get
        {
            if (IsRunning && LiveProgress is { } p) return p.Message;
            if (SelectedExperiment is { } stored)
            {
                var status = SweepProjection.StatusOf(stored.Experiment, ActiveRunningCaseIndex);
                return "Sweep: " + status.BadgeText;
            }
            return "Sweep: none";
        }
    }

    /// <summary>Counts the projects that were bound, so that a view can tell a new project from a refresh of the same one.</summary>
    internal int SessionsBound { get; private set; }

    public void BindSession(AuthoringSession next)
    {
        bool sameSession = ReferenceEquals(session, next);
        CancelRun();
        CancelOptimization();
        session = next;
        service = new SweepService(session, method, barrier, time);
        optService = new OptimizationService(session, method, time);
        ApplyProjectWaterFromSession(force: !sameSession);
        Preview = null;
        ValidationError = null;
        ValidationCode = null;
        StalePreviewBanner = null;
        LastBanner = null;
        HasDraft = false;
        SelectedAlphaDeg = null;
        NextSeriesId = null;
        NextVersion = 1;
        NextParentExperimentId = null;
        OptPreview = null;
        OptDraftVariables = [];
        SetOptimizationBanner(null, null);
        // The limit is an absolute number for the last wing; the root bending limit is a ratio and stays.
        OptTipDeflectionLimit = null;
        OptTipDeflectionInputError = null;
        SessionsBound++;
        PendingTradeoffReview = null;
        var list = Experiments;
        SelectedExperimentId = list.Count > 0 ? list[^1].Experiment.Id : null;
        SelectedCaseIndex = list.Count > 0 && list[^1].Experiment.Cases.Count > 0 ? 0 : -1;
        var optList = Optimizations;
        SelectedOptimizationId = optList.Count > 0 ? optList[^1].Experiment.Id : null;
        Notify();
    }

    public void SetSubTab(SweepSubTab tab)
    {
        if (ActiveSubTab == tab) return;
        ActiveSubTab = tab;
        CheckPreviewFreshness();
        Notify();
    }

    internal void BindWorkbench(WorkbenchController owner)
    {
        Workbench = owner;
        SetUnitPreferences(owner.UnitPreferences);
    }

    public void SetDisplayUnits(Units units) => SetUnitPreferences(
        (Workbench?.UnitPreferences ?? UnitPreferences).WithSystem(units));

    public void SetUnitPreferences(UnitPreferences prefs)
    {
        if (UnitPreferences == prefs) return;
        bool changeSpeed = Labels.SpeedUnit(UnitPreferences) != Labels.SpeedUnit(prefs);
        UnitPreferences = prefs;
        if (changeSpeed && SpeedUnit != PreferredSpeedUnit)
        {
            // Keep invalid drafts in their original unit until the designer fixes the input.
            try { SetSpeeds(SweepSchedule.ParseSpeeds(SpeedsText, SpeedUnit)); }
            catch (ContractError) { }
        }
        Notify();
    }

    private SweepSpeedUnit PreferredSpeedUnit =>
        UnitPreferences.SpeedMode == SpeedUnitMode.Knots || UnitPreferences.System == Units.Imperial
            ? SweepSpeedUnit.Knots : SweepSpeedUnit.MetersPerSecond;

    internal void SetSpeeds(IEnumerable<double> metersPerSecond)
    {
        SpeedUnit = PreferredSpeedUnit;
        SpeedsText = string.Join(", ", metersPerSecond.Select(v =>
            Labels.Speed(v, UnitPreferences).ToString("R", CultureInfo.InvariantCulture)));
    }

    public void SetSelectedAlpha(double? alphaDeg)
    {
        if (SelectedAlphaDeg == alphaDeg && ActiveXAxis == SweepXAxis.Speed) return;
        SelectedAlphaDeg = alphaDeg;
        ActiveXAxis = SweepXAxis.Speed;
        Notify();
    }

    public void NewSweep() => NewSweep(null);

    internal void NewSweep(double? baseSpeedMetersPerSecond)
    {
        HasDraft = true;
        NextSeriesId = null;
        NextVersion = 1;
        NextParentExperimentId = null;
        SweepName = "Baseline local sweep";
        SpeedUnit = PreferredSpeedUnit;
        SpeedsText = "10, 14, 18";
        ApplyProjectWaterFromSession(force: false);
        if (baseSpeedMetersPerSecond is { } speed) SetSpeeds([speed]);
        RefreshPreview();
    }

    public void NewVersionFromSelected()
    {
        if (SelectedExperiment is not { } stored) { NewSweep(); return; }
        var def = stored.Experiment.Definition;
        HasDraft = true;
        NextSeriesId = stored.Experiment.SeriesId;
        NextParentExperimentId = stored.Experiment.Id;
        NextVersion = Experiments.Where(e => e.Experiment.SeriesId == stored.Experiment.SeriesId).Max(e => e.Experiment.Version) + 1;
        SweepName = stored.Experiment.Name;
        SourceKind = def.SourceKind;
        Tier = def.Tier;
        SetSpeeds(def.SpeedsMetersPerSecond);
        AnglesText = string.Join(", ", def.AnglesDeg.Select(a => a.ToString("0.###", CultureInfo.InvariantCulture)));
        SetWater(new WaterSelection(def.Water, WaterFieldSource.Typed, WaterFieldSource.Typed));
        DepthSet = def.HRefMeters is not null;
        DepthText = def.HRefMeters is double h ? h.ToString("0.###", CultureInfo.InvariantCulture) : "";
        ActiveSubTab = SweepSubTab.ExperimentSetup;
        RefreshPreview();
    }

    public bool RefreshPreview()
    {
        HasDraft = true;
        ValidationError = null;
        ValidationCode = null;
        StalePreviewBanner = null;
        try
        {
            double? medianMs = MedianWallMs();
            int samples = measuredCaseWallMs.Count;
            if (SourceKind == SweepRecords.SourceGoalState)
            {
                var goal = GoalSnapshot ?? throw new ContractError("ANA-SWEEP-EMPTY", Labels.SweepNoGoalState);
                Preview = SweepSchedule.BuildFromGoalState(session, method, Tier, goal, medianMs, samples);
            }
            else
            {
                var speeds = SweepSchedule.ParseSpeeds(SpeedsText, SpeedUnit);
                var angles = SweepSchedule.ParseAngles(AnglesText);
                if (!double.TryParse(WaterTempText.Replace('−', '-'), NumberStyles.Float, CultureInfo.InvariantCulture, out double tempC) || !double.IsFinite(tempC))
                    throw new ContractError("ANA-INPUT-WATER", Labels.SweepInvalidValue("Water temperature", WaterTempText));
                var water = WaterTable.At(tempC, waterSelection.Water.SalinityGPerKg);
                double? hRef = null;
                if (DepthSet)
                {
                    if (!double.TryParse(DepthText.Replace('−', '-'), NumberStyles.Float, CultureInfo.InvariantCulture, out double h) || !double.IsFinite(h) || h <= 0)
                        throw new ContractError("ANA-INPUT-DEPTH", Labels.SweepInvalidValue("Reference depth h_ref", DepthText));
                    hRef = h;
                }
                Preview = SweepSchedule.BuildCartesian(session, method, Tier, speeds, angles, water, hRef,
                    medianWallMs: medianMs, measuredRunSamples: samples);
            }
            Notify();
            return true;
        }
        catch (ContractError error)
        {
            Preview = null;
            ValidationCode = error.Code;
            ValidationError = error.Reason ?? error.Message;
            Notify();
            return false;
        }
    }

    public bool CanQueue => HasDraft && Preview is not null && ValidationError is null && StalePreviewBanner is null && !IsRunning;

    public SweepExperiment? Queue()
    {
        string? prevStale = StalePreviewBanner;
        CheckPreviewFreshness();
        if (!CanQueue || Preview is null)
        {
            if (prevStale != StalePreviewBanner) Notify();
            return null;
        }
        try
        {
            var queued = service.Queue(Preview, SweepName, NextSeriesId, NextVersion, NextParentExperimentId);
            SelectedExperimentId = queued.Id;
            SelectedAlphaDeg = null;
            SelectedCaseIndex = queued.Cases.Count > 0 ? 0 : -1;
            NextSeriesId = null;
            NextVersion = 1;
            NextParentExperimentId = null;
            LastBanner = Labels.SweepQueuedBanner(queued.Definition.Tier == SweepRecords.TierEstimator ? Labels.EstimatorChip : Labels.VlmChip, queued.Version);
            Notify();
            return queued;
        }
        catch (ContractError error)
        {
            ValidationCode = error.Code;
            ValidationError = error.Reason ?? error.Message;
            Notify();
            return null;
        }
    }

    public async Task<SweepRunOutcome?> RunSelectedAsync()
    {
        if (IsRunning || SelectedExperiment is not { } stored) return null;
        IsRunning = true;
        ActiveRunningCaseIndex = 0;
        LastBanner = null;
        using var cts = new CancellationTokenSource();
        activeCts = cts;
        var progress = new Progress<SweepProgress>(p =>
        {
            LiveProgress = p;
            ActiveRunningCaseIndex = p.IsRunning && p.ActiveCaseIndex >= 0 ? p.ActiveCaseIndex : null;
            Notify();
        });
        Notify();
        try
        {
            var outcome = await service.RunAsync(stored.Experiment.Id, cts.Token, progress);
            RecordMeasuredWalls(outcome.Experiment);
            LastBanner = SweepProjection.StatusOf(outcome.Experiment).BannerText;
            Workbench?.RecordAudit("sweeps", "sweep.completed", outcome.Status.ToString().ToLowerInvariant(),
                $"{outcome.CompletedCases} completed, {outcome.FailedCases} failed, {outcome.CacheHits} cache hits.",
                durationMs: outcome.WallMs, persistInProjectSession: false);
            return outcome;
        }
        catch (ContractError error)
        {
            LastBanner = error.Reason ?? error.Message;
            return null;
        }
        finally
        {
            IsRunning = false;
            ActiveRunningCaseIndex = null;
            LiveProgress = null;
            activeCts = null;
            Notify();
        }
    }

    public void CancelRun()
    {
        try { activeCts?.Cancel(); }
        catch (ObjectDisposedException) { }
    }

    public async Task<SweepAttempt?> RetrySampleAsync(int caseIndex)
    {
        if (IsRunning || SelectedExperiment is not { } stored) return null;
        IsRunning = true;
        ActiveRunningCaseIndex = caseIndex;
        using var cts = new CancellationTokenSource();
        activeCts = cts;
        Notify();
        try
        {
            var att = await service.RetrySampleAsync(stored.Experiment.Id, caseIndex, cts.Token).ConfigureAwait(false);
            if (att.WallMs is double w && w > 0) measuredCaseWallMs.Add(w);
            return att;
        }
        catch (ContractError error)
        {
            LastBanner = error.Reason ?? error.Message;
            return null;
        }
        finally
        {
            IsRunning = false;
            ActiveRunningCaseIndex = null;
            LiveProgress = null;
            activeCts = null;
            Notify();
        }
    }

    public void ArchiveSelected()
    {
        if (IsRunning || SelectedExperiment is not { } stored || stored.Experiment.IsArchived) return;
        service.Archive(stored.Experiment.Id, "Archived from Sweeps results");
        LastBanner = Labels.SweepArchivedBanner;
        Notify();
    }

    public void SelectExperiment(string experimentId)
    {
        SelectedExperimentId = experimentId;
        SelectedAlphaDeg = null;
        var sel = SelectedExperiment;
        SelectedCaseIndex = sel is not null && sel.Experiment.Cases.Count > 0 ? 0 : -1;
        Notify();
    }

    public void SelectCase(int caseIndex)
    {
        if (SelectedCaseIndex == caseIndex) return;
        SelectedCaseIndex = caseIndex;
        Notify();
    }

    public void SetMetric(SweepCurveMetric metric)
    {
        if (ActiveMetric == metric) return;
        ActiveMetric = metric;
        Notify();
    }

    public void SetXAxis(SweepXAxis axis)
    {
        if (ActiveXAxis == axis) return;
        ActiveXAxis = axis;
        Notify();
    }

    public void SetShowTableTwin(bool show)
    {
        if (ShowTableTwin == show) return;
        ShowTableTwin = show;
        Notify();
    }

    public void CheckPreviewFreshness()
    {
        ApplyProjectWaterFromSession(force: false);
        if (Preview is null) { StalePreviewBanner = null; return; }
        try
        {
            WaterRecord? currentWater = TryCurrentWater();
            if (Preview.Definition.SourceKind != SweepRecords.SourceGoalState && currentWater is null)
            {
                StalePreviewBanner = Labels.SweepPreviewOutOfDate("water changed");
                return;
            }
            StalePreviewBanner = SweepSchedule.IsPreviewStale(Preview, session, method, Tier, out string? changed, currentWater) && changed is not null
                ? Labels.SweepPreviewOutOfDate(changed)
                : null;
        }
        catch (ContractError) { StalePreviewBanner = null; }
    }

    public SweepProjectionResult? CurrentProjection()
    {
        if (SelectedExperiment is not { } stored) return null;
        try { return SweepProjection.Project(session, stored, method, ActiveRunningCaseIndex); }
        catch (ContractError) { return null; }
    }

    public void NotifyExternalChange()
    {
        CheckPreviewFreshness();
        Notify();
    }

    private void RecordMeasuredWalls(SweepExperiment exp)
    {
        foreach (var att in exp.Attempts)
            if (att.State == SweepAttemptState.Completed && att.WallMs is double w && double.IsFinite(w) && w > 0)
                measuredCaseWallMs.Add(w);
    }

    private double? MedianWallMs()
    {
        if (measuredCaseWallMs.Count == 0) return null;
        var sorted = measuredCaseWallMs.OrderBy(v => v).ToArray();
        return sorted[sorted.Length / 2];
    }

    private void Notify() => Changed?.Invoke();

    // --- Area 4 Multipoint Optimization Loop (Wave 14, XS-02, RES-05, CAND-01) ---
    public string OptName { get; set; } = "Multipoint local optimization";
    public string OptTier { get; set; } = SweepRecords.TierVlmStrip;
    public bool OptSinglePointMode { get; set; }
    public int OptMaxEvaluations { get; set; } = 12;
    public double OptWallBudgetSeconds { get; set; } = 60.0;
    public int OptSeed { get; set; } = 42;
    public bool OptIncludeRootBendingProxy { get; set; } = OptimizationValidator.RootBendingLimitByDefault;

    /// <summary>True when the designer typed a root-bending ratio. An empty box leaves this false, which keeps the default row.</summary>
    public bool OptRootBendingLimitStated { get; set; }

    /// <summary>The typed ratio when <see cref="OptRootBendingLimitStated"/> is true. Explicit 1.00 is still stated.</summary>
    public double? OptRootBendingLimit { get; set; }

    /// <summary>Set when the box is not empty and not a finite number greater than zero. The preview then refuses before launch.</summary>
    public string? OptRootBendingInputError { get; set; }

    /// <summary>The tip deflection limit as typed, in percent of the semispan; null when the field is empty.</summary>
    public double? OptTipDeflectionLimit { get; set; }

    /// <summary>Set when the typed tip deflection limit is not a number. The preview refuses with these words.</summary>
    public string? OptTipDeflectionInputError { get; set; }

    public const string RootBendingInputRefusal =
        "The root bending limit is a number greater than zero, such as 0.90. Leave the box empty for the default limit.";

    public bool OptUnfreezeThickness { get; set; }
    public IReadOnlyList<OptimizationVariable> OptDraftVariables { get; private set; } = [];
    public OptimizationPreview? OptPreview { get; private set; }
    public string? SelectedOptimizationId { get; private set; }
    public bool IsOptimizationRunning => RunningOptimizationId is not null;
    /// <summary>The record that runs now; another one may be selected meanwhile.</summary>
    public string? RunningOptimizationId { get; private set; }
    public OptimizationProgress? OptLiveProgress { get; private set; }
    /// <summary>The words of the last action, only while the record that they speak for is the selected one.</summary>
    public string? OptimizationLastBanner => optimizationBanner.ExperimentId == SelectedOptimization?.Experiment.Id ? optimizationBanner.Text : null;
    private (string? ExperimentId, string? Text) optimizationBanner;
    private void SetOptimizationBanner(string? experimentId, string? text) => optimizationBanner = (experimentId, text);
    internal string? PendingTradeoffReview { get; set; }

    internal IReadOnlyList<OptimizationOperatingPoint> ReviewPoints =>
        SelectedOptimization?.Experiment.Definition.OperatingPoints ?? OptPreview?.Definition?.OperatingPoints
        ?? OptimizationValidator.BuildDefaultOperatingPoints(session).Points;

    public IReadOnlyList<StoredOptimizationExperiment> Optimizations
    {
        get
        {
            try { return session.ReadOptimizations(); }
            catch (ContractError) { return []; }
        }
    }

    public StoredOptimizationExperiment? SelectedOptimization
    {
        get
        {
            var list = Optimizations;
            if (list.Count == 0) return null;
            if (SelectedOptimizationId is not null)
            {
                var found = list.FirstOrDefault(o => o.Experiment.Id == SelectedOptimizationId);
                if (found is not null) return found;
            }
            return list[^1];
        }
    }

    public void SelectOptimization(string experimentId)
    {
        SelectedOptimizationId = experimentId;
        Notify();
    }

    public void NewOptimizationDraft()
    {
        OptName = "Multipoint local optimization";
        OptSinglePointMode = false;
        OptIncludeRootBendingProxy = OptimizationValidator.RootBendingLimitByDefault;
        OptRootBendingLimitStated = false;
        OptRootBendingLimit = null;
        OptRootBendingInputError = null;
        OptTipDeflectionLimit = null;
        OptTipDeflectionInputError = null;
        OptUnfreezeThickness = false;
        RefreshOptimizationPreview();
    }

    public void RefreshOptimizationPreview()
    {
        if ((OptRootBendingInputError ?? OptTipDeflectionInputError) is { } inputError)
        {
            OptPreview = new OptimizationPreview(
                Definition: null,
                CanQueue: false,
                RefusalCode: null,
                RefusalMessage: inputError,
                AdvisoryCode: null,
                AdvisoryMessage: null,
                OperatingPointCount: 0,
                FreeVariableCount: 0,
                PointsPerFreeVariable: 0,
                MaxEvaluations: OptMaxEvaluations,
                TierEnvelopeNote: "",
                CavitationNote: "",
                ConstraintSummaryRows: []);
            Notify();
            return;
        }
        try
        {
            var snap = session.Snapshot();
            var vars = OptimizationValidator.BuildDefaultVariables(snap.Source);
            if (OptUnfreezeThickness)
                vars = vars.Select(v => v.Channel == "thickness" ? v with { Frozen = false } : v).ToArray();
            OptDraftVariables = vars;

            var (defaultPoints, goalRef, water) = OptimizationValidator.BuildDefaultOperatingPoints(session);
            var points = OptSinglePointMode ? defaultPoints.Take(1).ToArray() : defaultPoints;
            var objectives = OptimizationValidator.BuildDefaultObjectives(points);
            var constraints = RootBendingConstraints();

            var req = new OptimizationDraftRequest(
                Name: OptName,
                Tier: OptTier,
                Water: water,
                OperatingPoints: points,
                Objectives: objectives,
                Constraints: constraints,
                Variables: vars,
                RobustnessRule: "nominal",
                MaxEvaluations: OptMaxEvaluations,
                WallBudgetSeconds: OptWallBudgetSeconds,
                Seed: OptSeed,
                GoalStateRef: OptSinglePointMode ? null : goalRef,
                MaxTipDeflectionPercentSemispan: OptTipDeflectionLimit);

            OptPreview = OptimizationValidator.BuildPreview(session, method, req);
        }
        catch (ContractError ex)
        {
            OptPreview = new OptimizationPreview(
                Definition: null,
                CanQueue: false,
                RefusalCode: ex.Code,
                RefusalMessage: ex.Reason ?? ex.Message,
                AdvisoryCode: null,
                AdvisoryMessage: null,
                OperatingPointCount: 0,
                FreeVariableCount: 0,
                PointsPerFreeVariable: 0,
                MaxEvaluations: OptMaxEvaluations,
                TierEnvelopeNote: "",
                CavitationNote: "",
                ConstraintSummaryRows: []);
        }
        Notify();
    }

    /// <summary>
    /// Unchecked omits the bending row. Checked and blank keeps the default row. Checked with a typed ratio, including 1.00,
    /// uses the stated row so the Estimator can tell it from the default.
    /// </summary>
    private IReadOnlyList<OptimizationConstraintRow> RootBendingConstraints()
    {
        if (!OptIncludeRootBendingProxy)
            return OptimizationValidator.BuildDefaultConstraints(includeRootBendingProxy: false);
        if (OptRootBendingLimitStated && OptRootBendingLimit is { } limit)
        {
            var rows = OptimizationValidator.BuildDefaultConstraints(includeRootBendingProxy: false).ToList();
            rows.Add(OptimizationValidator.StatedRootBendingLimit(limit));
            return rows;
        }
        return OptimizationValidator.BuildDefaultConstraints(includeRootBendingProxy: true);
    }

    public bool QueueOptimization()
    {
        if (OptPreview is null) RefreshOptimizationPreview();
        if (OptPreview is not { CanQueue: true }) return false;
        try
        {
            var queued = optService.Queue(OptPreview, OptName);
            SelectedOptimizationId = queued.Id;
            SetOptimizationBanner(queued.Id, $"Queued {queued.Name} (budget {queued.Definition.MaxEvaluations} evals, seed {queued.Definition.Seed}).");
            Notify();
            return true;
        }
        catch (ContractError ex)
        {
            SetOptimizationBanner(SelectedOptimization?.Experiment.Id, ex.Reason ?? ex.Message);
            Notify();
            return false;
        }
    }

    public async Task<OptimizationRunOutcome?> RunSelectedOptimizationAsync()
    {
        if (IsOptimizationRunning || SelectedOptimization is not { } stored) return null;
        string id = stored.Experiment.Id;
        RunningOptimizationId = id;
        SetOptimizationBanner(id, "Running local optimization…");
        activeOptCts?.Dispose();
        activeOptCts = new CancellationTokenSource();
        var progress = new Progress<OptimizationProgress>(p =>
        {
            OptLiveProgress = p;
            Notify();
        });
        Notify();

        try
        {
            var outcome = await optService.RunAsync(id, activeOptCts.Token, progress);
            PendingTradeoffReview = outcome is { FeasibleCount: 0, Cancelled: false, StoppedAtDocSize: false }
                ? outcome.Experiment.Id : null;
            string ended = $"{OptimizationCopy.TerminationLabel(outcome.TerminationReason)} · {outcome.EvaluationsRun} evals · {outcome.FeasibleCount} feasible · {outcome.CandidateCount} Pareto candidates." +
                (outcome.NotJudgedStatement is { } notJudged ? $" {notJudged}" : "");
            SetOptimizationBanner(id, ended);
            Workbench?.RecordAudit("optimize", "optimization.completed", outcome.TerminationReason,
                ended, durationMs: outcome.WallMs, persistInProjectSession: false);
            return outcome;
        }
        catch (ContractError ex)
        {
            SetOptimizationBanner(id, ex.Reason ?? ex.Message);
            return null;
        }
        finally
        {
            RunningOptimizationId = null;
            OptLiveProgress = null;
            Notify();
        }
    }

    public void CancelOptimization()
    {
        try { activeOptCts?.Cancel(); } catch (ObjectDisposedException) { }
    }

    public void ArchiveSelectedOptimization()
    {
        if (SelectedOptimization is not { } stored) return;
        try
        {
            optService.Archive(stored.Experiment.Id, "Archived by user");
            SetOptimizationBanner(stored.Experiment.Id, $"Archived {stored.Experiment.Name}.");
        }
        catch (ContractError ex)
        {
            SetOptimizationBanner(stored.Experiment.Id, ex.Reason ?? ex.Message);
        }
        Notify();
    }

    public string? AcceptOptimizationCandidate(string candidateId)
    {
        if (SelectedOptimization is not { } stored) return null;
        try
        {
            string acceptedId = optService.AcceptCandidate(stored.Experiment.Id, candidateId);
            SetOptimizationBanner(stored.Experiment.Id, $"Accepted candidate into CAD as revision {acceptedId[..8]}.");
            onOptimizationCandidateAccepted?.Invoke(acceptedId);
            Notify();
            return acceptedId;
        }
        catch (ContractError ex)
        {
            SetOptimizationBanner(stored.Experiment.Id, ex.Reason ?? ex.Message);
            Notify();
            return null;
        }
    }
}
