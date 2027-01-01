using System.Diagnostics;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Threading;
using CfdWorkbench.Analysis.LiveGpu;
using CfdWorkbench.Analysis;
using CfdWorkbench.Analysis.Results;
using CfdWorkbench.Analysis.Studio;
using CfdWorkbench.Core;
using CfdWorkbench.Core.Explain;
using CfdWorkbench.Core.Studio;
using CfdWorkbench.Core.WingDesign;

namespace CfdWorkbench.Desktop.Studio;

public sealed partial class StudioWorkspaceView
{
    private UnitPreferences DisplayUnits => controller?.UnitPreferences ?? UnitPreferences.RiderDefault();
    private double? curveAlpha;
    private StudioLocalEvaluation? curveEvaluation;
    private UnitPreferences? curveUnits;

    private string ForceText(double newtons) =>
        double.IsNaN(newtons) ? StudioCopy.NotRecorded : FormattableString.Invariant($"{Labels.Force(newtons, DisplayUnits):0.##} {Labels.ForceUnit(DisplayUnits)}");
    private string SpeedText(double mps) =>
        FormattableString.Invariant($"{Labels.Speed(mps, DisplayUnits):0.##} {Labels.SpeedUnit(DisplayUnits)}");
    private string KnotText(double knots) => SpeedText(knots * DisciplinePresets.KnotsToMps);

    internal Task ActiveAdjustment { get; private set; } = Task.CompletedTask;

    private void WireSessionControls()
    {
        StudioUnitsToggleButton.Click += (_, _) =>
        {
            if (controller == null) return;
            controller.AnalysisUnits = DisplayUnits.System == Units.Metric ? Units.Imperial : Units.Metric;
            RefreshAllSurfaces();
        };
        // Keep the terminal stream borderless, including the hidden warning band.
        StudioInfeasibleGrillCard.Resources["HairlineThickness"] = default(Thickness);
        StudioInfeasibleGrillCard.Resources["WarningBandBorder"] = default(Thickness);
        StudioInfeasibleGrillCard.OnStatusReported = status => OnStatusReported?.Invoke(status);
        StudioInfeasibleGrillCard.OnAdjustmentCommitted = adjustment => ActiveAdjustment = ApplyAdjustmentAsync(adjustment);
    }

    private void RefreshPerformanceCurve()
    {
        var units = DisplayUnits;
        wingPane?.UpdateUnits(units);
        SweepCurveEmptyText.Text = IsWorkingOutVerdict && latestLocalEval is null ? StudioVerdictWords.WorkingOut : StudioCopy.SpeedCurveNone;
        if (curveUnits == units && ReferenceEquals(curveEvaluation, latestLocalEval)) return;
        curveEvaluation = latestLocalEval;
        curveUnits = units;
        string caption = $"Units: {units.System} ({Labels.ForceUnit(units)}, {Labels.SpeedUnit(units)})";
        StudioUnitsToggleButton.Content = caption;
        AutomationProperties.SetName(StudioUnitsToggleButton, caption + " · Switch units");
        StudioAlphaSwitcherPanel.Children.Clear();
        StudioLiftDragChart.IsVisible = false;
        StudioLiftDragChart.Update(null, -1);
        SweepCurveEmptyText.IsVisible = !SweepCurveChart.IsVisible;
        if (controller?.Inspection == null || controller.ActiveSession.CurrentAcceptedId == null) return;
        var session = controller.ActiveSession;
        var data = ResultsPerformanceChartBuilder.BuildForSession(session, "cfd", units, curveAlpha);
        if (!HasCurve(data)) data = ResultsPerformanceChartBuilder.BuildForSession(session, "local", units, curveAlpha);
        if (!HasCurve(data) && latestLocalEval is { } local && local.SurfaceHash == controller.Inspection.Authored.Binding.SurfaceHash)
            data = StudioOrchestrator.EstimateCurve(local, units, curveAlpha);
        if (!HasCurve(data)) return;
        // The 300 px rail needs short in-plot labels. Preserve tier and axis units.
        data = data with
        {
            Title = FormattableString.Invariant($"Lift & drag · α {data.SelectedAlphaDeg:0.##}°"),
            Subtitle = data.SourceTierBadge ?? data.Subtitle,
            Series = data.Series.Select(s => s with { Label = s.UseSecondaryYAxis ? "Drag" : "Lift" }).ToArray()
        };
        StudioLiftDragChart.Update(data, -1);
        StudioLiftDragChart.IsVisible = true;
        SweepCurveEmptyText.IsVisible = false;
        AutomationProperties.SetName(StudioLiftDragChart, $"{data.Title} · {data.SourceTierBadge} · {data.YAxisLabel} · {data.SecondaryYAxisLabel}");
        foreach (double alpha in data.AvailableAlphasDeg)
        {
            string label = FormattableString.Invariant($"α {alpha:0.##}°");
            var pill = new ToggleButton { Content = label, Classes = { "prop-seg" }, IsChecked = alpha == data.SelectedAlphaDeg };
            Describe(pill, $"Show lift and drag at {label} angle of attack");
            pill.Click += (_, _) =>
            {
                curveAlpha = alpha;
                curveUnits = null;
                RefreshPerformanceCurve();
                StudioAlphaSwitcherPanel.Children.OfType<ToggleButton>().FirstOrDefault(b => b.IsChecked == true)?.Focus();
            };
            StudioAlphaSwitcherPanel.Children.Add(pill);
        }
        if (!IsSolveRunning && !LiveCurves.IsVisible) ShowSidePaneChartOnArrival(SidePaneChart.SpeedCurve);

        static bool HasCurve(SweepChartData chart) => chart.UnavailableReason == null && chart.Series.Count == 2 &&
            !chart.TableRows.Any(row => row.Freshness == SweepCaseFreshness.Historical) &&
            chart.Series.All(s => s.PrimarySegments.Any(segment => segment.Points.Count > 1));
    }

    private InfeasibleGrillInput WalkthroughInput()
    {
        var previous = controller?.ActiveSession.ReadStudioSession()?.Decisions?.LastOrDefault(d => d.StandingVetoes?.Count > 0);
        var failures = (activeWingGoalSeek?.Candidates.Where(c => !c.Feasible && !IsNotDecided(c)).Select(WingGuardReason) ?? [])
            .Concat(previous?.StandingVetoes ?? []).Distinct().ToArray();
        bool imperial = DisplayUnits.System == Units.Imperial;
        var doc = activeFoilReq ?? DefaultFoilReq2.Value;
        var input = InfeasibleParameterGriller.FromFoilReq2(doc, failures, imperial);
        if (activeWingRequest is { } request)
        {
            var wing = InfeasibleParameterGriller.FromWingBrief(request, activeWingBrief, failures, imperial);
            return doc.FindConstraint("target_ar") != null
                ? wing with { MinAspectRatio = input.MinAspectRatio, MaxAspectRatio = input.MaxAspectRatio }
                : wing;
        }
        return input with
        {
            TipTaperRatio = doc.FindConstraint("taper")?.Quantity?.Value ?? input.TipTaperRatio,
            TopSpeedKnots = doc.FindObjective("top_speed")?.Quantity?.Value ?? input.TopSpeedKnots,
            CruiseSpeedKnots = doc.FindObjective("cruise_speed")?.Quantity?.Value ?? input.CruiseSpeedKnots
        };
    }

    private void OpenWalkthrough(string? residual = null)
    {
        StudioInfeasibleGrillCard.BindSession(WalkthroughInput(), postRunResidualBanner: residual);
        Dispatcher.UIThread.Post(() =>
        {
            if (StudioInfeasibleGrillCard.IsEffectivelyVisible)
                StudioInfeasibleGrillCard.BringIntoView();
        }, DispatcherPriority.Background);
    }

    private async Task<StudioCommandOutcome> AnalyzeCandidateAsync(StudioSlashCommand.Analyze command, Stopwatch sw)
    {
        var end = await WorkOutWholeVerdictAsync();
        var input = WalkthroughInput();
        var plan = InfeasibleParameterGriller.BuildPlan(input);
        var lines = new List<string>();
        if (command.FocusText.Length > 0) lines.Add(SanitizeUserText(command.FocusText));
        if (latestLocalEval is { } local)
        {
            string drag = local.TotalDragNewtons is { } d ? ForceText(d) : local.Point is null ? local.DragNotAssessed ?? "not recorded" : StudioVerdictWords.NotAssessed(local, DisplayUnits);
            string takeoff = local.TakeoffKnots is { } t && local.Point?.Load is { } carried ? StudioVerdictWords.LowestSpeed(t, carried, DisplayUnits) : "Lowest speed not computed: the brief gives no load.";
            if (local.Point is { } at) lines.Add(StudioVerdictWords.Point(at, DisplayUnits));
            lines.Add($"Accepted foil at {SpeedText(local.SpeedMps)} · Lift {ForceText(local.LiftNewtons)} · Drag {drag}");
            if (local.Screens is { } screens && StudioScreenWords.Flagged(screens, local.Point?.Load, DisplayUnits) is { } flagged) lines.Add(flagged);
            lines.Add(takeoff + (local.Screens is null ? local.ScreensNotComputed is { } missing ? " " + missing : "" : " " + StudioScreenWords.Pressure(local.Screens, local.Point?.Load, DisplayUnits)));
            lines.Add(FormattableString.Invariant($"AR {local.AspectRatio:0.##} · span {local.SpanMeters * 1000:0} mm"));
        }
        else if (controller?.Inspection is not null) lines.Add(end.Value is null ? end.Reason : StudioVerdictWords.Replaced);
        string? activeSurfaceHash = controller?.Inspection?.Authored.Binding.SurfaceHash;
        var liveGpuFrame = LatestLiveGpuFrame ?? controller?.LatestLiveGpuFrame;
        if (liveGpuFrame is not null &&
            !string.IsNullOrEmpty(activeSurfaceHash) &&
            string.Equals(liveGpuFrame.Bundle.Provenance.SurfaceHash, activeSurfaceHash, StringComparison.Ordinal))
        {
            var tel = liveGpuFrame.Telemetry;
            lines.Add(string.Create(
                System.Globalization.CultureInfo.InvariantCulture,
                $"Live GPU preview at {tel.SpeedKnots:0.0} kn, {tel.AlphaDeg:+0.0;-0.0;0.0} deg (step {tel.TotalSteps}) · {LiveGpuEstimate.Headline(tel)}"));
        }
        if (wingPane?.Selected is { } selected && WingIsCurrent())
        {
            lines.Add($"{selected.CandidateSlug} · " + (selected.Feasible ? "feasible" : WingGuardReason(selected)));
            if (selected.WeightedDragN > 0) lines.Add($"Candidate drag · {ForceText(selected.WeightedDragN)}");
            if (selected.SmallestMargin is { } screen) lines.Add(MarginLine(screen));
        }
        lines.Add(FormattableString.Invariant($"Brief · AR {input.MinAspectRatio:0.##}–{input.MaxAspectRatio:0.##} · span {input.MaxSpanMm:0} mm · taper {input.TipTaperRatio:0.##}"));
        lines.Add(plan.DiagnosisSummary);
        lines.AddRange(input.FailureSummaries ?? []);
        if (controller?.ActiveSession.ReadStudioSession()?.Decisions?.LastOrDefault() is { } decision)
        {
            lines.Add($"Last decision · {decision.Outcome} · {decision.SelectedCandidateSlug}");
            lines.AddRange(StudioExplainBuilder.DecisionLines(decision, FormatDecisionMetric, latestLocalEval is { Point: not null } open ? LocalNumbers(open) : null));
        }
        var result = SessionReply(command.RawCommand, "analyze", string.Join("\n", lines), sw);
        if (command.OpenGrill)
        {
            await InputFirst();
            OpenWalkthrough();
        }
        return result;
    }

    private void UpdateWalkthrough(WingGoalSeekReport report)
    {
        if (report.TerminationReason == "all-vetoed" || (report.FeasibleCount == 0 && !report.Candidates.Any(IsNotDecided)))
        {
            bool rerun = StudioInfeasibleGrillCard.IsBusy;
            OpenWalkthrough();
            if (rerun) StudioInfeasibleGrillCard.ShowResidualOutcome("Some limits still conflict. Review the remaining gaps.");
        }
        else StudioInfeasibleGrillCard.Clear();
    }

    private async Task ApplyAdjustmentAsync(InfeasibleGrillAdjustment adjustment)
    {
        if (TryRejectWhileStudioBusy(out _)) return;
        var card = StudioInfeasibleGrillCard;
        card.SetBusy(true, "Re-running design with updated parameter choices…");
        applyingInfeasibleGrillAdjustment = true;
        pendingGrillWashoutDeg = adjustment.RevisedRequest.TargetWashoutDeg;
        pendingGrillRootTcPercent = adjustment.RevisedRequest.TargetRootThicknessPercent;
        try
        {
            // The structured adjustment carries both total load and its components. Compile one load source only.
            var r = adjustment.RevisedRequest;
            var args = new StudioWingBriefArgs(NormalizeDisciplineForWingBrief(r.Discipline),
                r.MassKg == null ? r.LoadN : null, r.MassKg, r.KitKg, r.SpeedsKn, r.DepthM, r.MaxSpanM, r.TargetAreaM2,
                Taper: r.Taper);
            var command = new StudioSlashCommand.Wing(adjustment.WingSlashCommand, "run", args);
            var result = await ExecuteWingEndToEndLoopAsync(command, command.RawCommand, Stopwatch.StartNew());
            RecordDecision("grill.apply", result.Succeeded ? "applied" : "refused", adjustment.WingSlashCommand, adjustment.SummaryLine, null);
            if (!result.Succeeded) card.ShowResidualOutcome(result.ReceiptLine);
            else if (IsCouncilConsentPending) card.ShowResidualOutcome("Review the council request to continue.");
        }
        catch (ContractError error)
        {
            RecordDecision("grill.apply", "refused", adjustment.WingSlashCommand, adjustment.SummaryLine, null);
            card.ShowResidualOutcome(SanitizeUserText(error.Reason ?? "Review the adjusted brief and try again."));
        }
        finally
        {
            applyingInfeasibleGrillAdjustment = false;
            pendingGrillWashoutDeg = null;
            pendingGrillRootTcPercent = null;
            card.SetBusy(false);
        }
    }
}
