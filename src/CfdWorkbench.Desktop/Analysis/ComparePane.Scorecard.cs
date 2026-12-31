using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.VisualTree;
using CfdWorkbench.Analysis;
using CfdWorkbench.Core;
using CfdWorkbench.Core.Explain;
using CfdWorkbench.Core.Notebook;
using CfdWorkbench.Core.Studio;
using CfdWorkbench.Desktop.Shell;

namespace CfdWorkbench.Desktop.Analysis;

public partial class ComparePane
{
    private readonly ComboBox[] revisionPickers = [new(), new(), new()];
    private string? currentAcceptedId;
    private bool fillingRevisions;

    private void InitializeScorecard()
    {
        CompareModes.Children.Insert(1, EngineeringHelp.Create("scorecard.goal-status"));
        GoalModeButton.Click += (_, _) =>
        {
            GoalView.IsVisible = !GoalView.IsVisible;
            RunView.IsVisible = !GoalView.IsVisible;
            string label = GoalView.IsVisible ? "Compare two runs" : "Goal Scorecard (3-Revision)";
            GoalModeButton.Content = label;
            AutomationProperties.SetName(GoalModeButton, label);
            ToolTip.SetTip(GoalModeButton, GoalView.IsVisible
                ? "Return to the two-run comparison with your previous selections"
                : "Compare up to three CAD revisions against the active design goals");
            RefreshScorecard();
        };
        EvaluateRevisionButton.Click += (_, _) =>
        {
            if (controller is not { AnalysisRunning: false } source) return;
            if (this.FindAncestorOfType<ShellHost>()?.ModelView.FindControl<ConditionsBand>("AnalysisConditionsBand") is { } band)
                band.Activate();
            else
                _ = source.EvaluateAnalysisAsync(source.AnalysisOperatingPoint, source.AnalysisWater);
        };
        for (int i = 0; i < revisionPickers.Length; i++)
        {
            string label = $"Rev {(char)('A' + i)}";
            var picker = revisionPickers[i];
            AutomationProperties.SetName(picker, label);
            ToolTip.SetTip(picker, $"Choose an accepted revision for {label} or leave this column empty");
            picker.SelectionChanged += (_, _) =>
            {
                if (!fillingRevisions) RefreshScorecard();
            };
            RevisionPickers.Children.Add(new TextBlock
            {
                Text = label, Classes = { "pnl-cell" }, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center
            });
            RevisionPickers.Children.Add(picker);
        }
    }

    private void RefreshScorecard()
    {
        GoalRows.Children.Clear();
        EvaluateRevisionButton.IsVisible = false;
        if (controller?.Inspection is null)
        {
            currentAcceptedId = null;
            RevisionPickers.IsVisible = false;
            Note("Open a foil to compare its accepted revisions.");
            return;
        }

        var session = controller.ActiveSession;
        var runs = controller.CompareRuns.Runs
            .Where(r => r is { Integrity: RunIntegrity.Intact, Run.Outcome: RunOutcome.Completed, Run.Tier: "vlm-strip" })
            .Select(r => r.Run).ToArray();
        EvaluateRevisionButton.IsVisible = !runs.Any(r => r.Inputs.AcceptedId == session.CurrentAcceptedId);
        EvaluateRevisionButton.IsEnabled = !controller.AnalysisRunning;
        if (!GoalView.IsVisible) return;

        RevisionPickers.IsVisible = true;
        try
        {
            if (currentAcceptedId != session.CurrentAcceptedId)
            {
                FillRevisions(session, controller.CurrentRevisionOrdinal);
                currentAcceptedId = session.CurrentAcceptedId;
            }
            var labels = revisionPickers.Where(p => p.SelectedIndex > 0).Select(p => (string)p.SelectedItem!).ToArray();
            if (labels.Length == 0) { Note("Choose a revision to see its goals."); return; }
            if (labels.Distinct().Count() != labels.Length)
            {
                Note("Choose different revisions or leave an unused column empty.");
                return;
            }

            var goals = ActiveGoals(session);
            var snapshots = new List<RevisionSnapshotInput>();
            var unknown = new List<byte[]>();
            var coefficientsOf = Compare.Derivation(session.AcceptedSourceOf);
            foreach (string label in labels)
            {
                if (session.AcceptedByLabel(label) is not { } revision)
                {
                    Note($"The source for {label} is unavailable.");
                    return;
                }
                var run = runs.LastOrDefault(r => r.Inputs.AcceptedId == revision.AcceptedId);
                double? glide = null;
                string evidence = "Geometry only";
                if (run is not null)
                {
                    var coefficients = coefficientsOf(run);
                    var lift = Compare.Dimensional(run, coefficients).L;
                    var drag = Loads.WingDrag(run, 4).Value;
                    if (drag is > 0) glide = lift / drag;
                    string depth = run.Op.HRef is { } h ? FormattableString.Invariant($"{h:0.###} m") : "depth unset";
                    var prefs = controller.UnitPreferences;
                    evidence = FormattableString.Invariant(
                        $"VLM + strip · {Labels.Speed(run.Op.Speed, prefs):0.###} {Labels.SpeedUnit(prefs)} · α {run.Op.AlphaDeg:0.###}° · {run.Water.TemperatureC:0.#} °C · {run.Water.SalinityGPerKg:0.#} g/kg · {depth}");
                }
                snapshots.Add(WingLowestSpeed.Into(RevisionSnapshotInput.FromFoilBytes(revision.Source, label, evidence, cruiseGlideLd: glide),
                    revision.Source, goals.RiderLoadNewtons, controller.AnalysisWater.Rho, work: false));
                if (snapshots[^1].LowestSpeedNotComputed == WingLowestSpeed.Working) unknown.Add(revision.Source);
            }
            if (unknown.Count > 0) _ = WorkOutLowestSpeeds(unknown, goals.RiderLoadNewtons!.Value, controller.AnalysisWater.Rho);
            RenderScorecard(RevisionGoalScorecard.Compare(goals, snapshots), snapshots);
            if (goals.RiderLoadNewtons is { } load)
                Note(FormattableString.Invariant($"Target load {Labels.Force(load, controller.UnitPreferences):0.##} {Labels.ForceUnit(controller.UnitPreferences)}"));
        }
        catch (ContractError error)
        {
            Note($"Cannot score this selection. {error.Reason ?? error.Message}");
        }
    }

    private Task lowestSpeedWork = Task.CompletedTask;

    /// <summary>True while the lowest speed of a chosen revision is worked out, which takes about a second for a new shape.</summary>
    internal bool IsWorkingOutLowestSpeed => !lowestSpeedWork.IsCompleted;

    private async Task WorkOutLowestSpeeds(IReadOnlyList<byte[]> sources, double loadNewtons, double density)
    {
        if (IsWorkingOutLowestSpeed) return;   // the refresh at its end asks for what is still missing
        await (lowestSpeedWork = Task.Run(() =>
        {
            foreach (byte[] source in sources) WingLowestSpeed.Knots(source, loadNewtons, density);
        }));
        RefreshScorecard();
    }

    private void FillRevisions(AuthoringSession session, int current)
    {
        // Undo can leave newer revisions in the session. Read only the chosen three sources for scoring.
        int last = current;
        while (session.AcceptedByLabel($"r{last + 1}") is not null) last++;
        string[] choices = ["—", .. Enumerable.Range(1, last).Select(i => $"r{i}")];
        fillingRevisions = true;
        try
        {
            for (int i = 0; i < revisionPickers.Length; i++)
            {
                var picker = revisionPickers[i];
                picker.ItemsSource = choices;
                int index = Math.Max(1, current - 2) + i;
                picker.SelectedIndex = index <= current ? index : 0;
            }
        }
        finally { fillingRevisions = false; }
    }

    private static RevisionGoalTargets ActiveGoals(AuthoringSession session)
    {
        if (session.ReadStudioSession()?.FoilReqs.LastOrDefault() is { } studio &&
            FoilReq2Parser.Parse(StudioRecords.JoinChunks(studio.DslLines)) is { IsValid: true, Document: { } req2 })
            return RevisionGoalTargets.FromFoilReq2(req2);
        if (session.ReadNotebookSession()?.Requirements.LastOrDefault() is { } notebook &&
            FoilReqParser.Parse(NotebookRecords.JoinChunks(notebook.DslLines)) is { IsValid: true, Document: { } req1 })
            return RevisionGoalTargets.FromFoilReq1(req1, "Active Notebook brief");
        if (session.ReadSetup()?.GoalStates.LastOrDefault() is { } setup)
            return RevisionGoalTargets.FromGoalState(setup);
        return DefaultGoals.Value;
    }

    private static readonly Lazy<RevisionGoalTargets> DefaultGoals = new(SurfGoals);

    private static RevisionGoalTargets SurfGoals()
    {
        var surf = DisciplinePresets.ResolvePurpose("surf");
        var defaults = DisciplinePresets.BuildGoalState("scorecard-preview", null, null, surf,
            DisciplinePresets.DefaultSoftTargets(surf.Preset));
        return RevisionGoalTargets.FromGoalState(defaults, $"{surf.Preset.Name} preset defaults");
    }

    private void RenderScorecard(RevisionGoalScorecardReport report, IReadOnlyList<RevisionSnapshotInput> snapshots)
    {
        Note(report.PlainEnglishSummary);
        Note("Deltas use the first selected revision.");
        if (snapshots.Any(s => s.CruiseGlideLd.HasValue))
            Note("Wing L/D uses each revision’s latest local run at Ncrit 4. Check speed and angle before comparing.");
        foreach (var snapshot in snapshots) Note($"{snapshot.RevisionLabel} · {snapshot.ProvenanceNote}");

        string columns = "*,*," + string.Join(",", report.RevisionLabels.Select(_ => "*"));
        int[] values = [.. Enumerable.Range(2, report.RevisionLabels.Count)];
        GoalRows.Children.Add(HeaderLine(columns, ["Measure", "Target", .. report.RevisionLabels], values));
        foreach (var row in report.Rows)
        {
            var line = Line(columns, [row.Label, row.TargetDisplay, .. row.Cells.Select(CellText)], false, values);
            foreach (var cell in line.Children.OfType<TextBlock>()) cell.TextWrapping = TextWrapping.Wrap;
            GoalRows.Children.Add(line);
        }
        foreach (string notice in report.MandatoryNotices) Note(notice);
    }

    private static string CellText(RevisionMetricCell cell)
    {
        string status = cell.Status switch
        {
            GoalSatisfactionKind.Met => "Met",
            GoalSatisfactionKind.Gap => "Gap",
            GoalSatisfactionKind.TightMargin => "Tight margin",
            _ => ""
        };
        string delta = cell.DeltaVsFirstDisplay is { } change ? $" ({change})" : "";
        return (cell.FormattedValue + delta + "\n" + status).TrimEnd();
    }

    private void Note(string text) => GoalRows.Children.Add(new TextBlock
    {
        Text = text, Classes = { "pnl-note" }, TextWrapping = TextWrapping.Wrap
    });
}
