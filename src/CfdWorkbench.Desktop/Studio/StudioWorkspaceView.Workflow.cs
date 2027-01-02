using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Media;
using Avalonia.VisualTree;
using CfdWorkbench.Analysis;
using CfdWorkbench.Analysis.Studio;
using CfdWorkbench.Core;
using CfdWorkbench.Core.Explain;
using CfdWorkbench.Core.Studio;
using CfdWorkbench.Desktop.Common;
using CfdWorkbench.Desktop.Shell;
using CfdWorkbench.Persistence;

namespace CfdWorkbench.Desktop.Studio;

public partial class StudioWorkspaceView
{
    internal static ExplainFlyoutButton ExplainAt(Control owner, string topic) =>
        new(topic, t => (owner as StudioWorkspaceView ?? owner.FindAncestorOfType<StudioWorkspaceView>())
            ?.StageCommand("/explain " + (t.StudioExplainQuery ?? t.Title)));

    internal static void Describe(Button button, string tip)
    {
        ToolTip.SetTip(button, tip);
        if (string.IsNullOrEmpty(AutomationProperties.GetName(button)))
            AutomationProperties.SetName(button, button.Content as string ?? tip);
    }

    private void WireWorkflow()
    {
        void Beside(Control anchor, string topic)
        {
            if (anchor.Parent is Panel parent)
                parent.Children.Insert(parent.Children.IndexOf(anchor) + 1, ExplainAt(this, topic));
        }

        Describe(Stage2RunsFolderPanel.FindControl<Button>("ChangeFolderButton")!, "Choose where to store simulation runs");
        Describe(Stage2RunsFolderPanel.FindControl<Button>("UseDefaultFolderButton")!, "Restore the default simulation runs folder");
        Beside(ProofSummaryChip, "workflow.proof-gates");
        Beside(LayerSurfaceCpToggle, "section.cp-envelope");
        Beside(LayerWallShearToggle, "cfd.wall-shear-reversal");
        Beside(LayerTipVortexToggle, "cfd.q-criterion-vortex");
        Beside(SectionCpStateText, "section.cp-envelope");
        StiffnessHeading.Children.Add(ExplainAt(this, "struct.cantilever-deflection"));
        FineTuneCadButton.Click += (_, _) => OpenManual(WorkbenchArea.Cad);
        EditSectionAtEtaButton.Click += async (_, _) => await OpenSectionAsync();
        SolveIn3DButton.Click += async (_, _) => await ExecuteUiSecondaryCommandAsync("/solve");
        RunPolarSweepButton.Click += (_, _) => OpenManual(WorkbenchArea.Experiment);
    }

    private void OpenManual(WorkbenchArea area)
    {
        if (this.FindAncestorOfType<ShellHost>() is { } host) host.SwitchToManualArea(area);
        else OnToggleManualWorkbench?.Invoke();
    }

    private async Task OpenSectionAsync()
    {
        if (this.FindAncestorOfType<ShellHost>() is { } host)
            await host.OpenCadAtStationAsync(Math.Abs(FlowViewport.SliceEta), enterSectionEditor: true);
        else OnToggleManualWorkbench?.Invoke();
    }

    private AiNextActionItem CadAction => new("Inspect in 4-view CAD", "Open the current wing in Manual CAD (Ctrl+\\ switches workspaces)",
        () => OpenManual(WorkbenchArea.Cad));
    private AiNextActionItem SetupAction => new("Open Setup physics", "Review loading, water and operating points",
        () => OpenManual(WorkbenchArea.Setup));

    private void AppendFollowUps(StackPanel block, StudioStreamEntry entry)
    {
        bool refused = entry.Kind == "refusal";
        bool declined = entry.Summary == StudioCopy.CouncilConsentDeclinedReceipt;
        bool isSeedOrVisualize = entry.CommandOrPrompt.StartsWith("/seed", StringComparison.OrdinalIgnoreCase)
            || entry.CommandOrPrompt.StartsWith("/visualize", StringComparison.OrdinalIgnoreCase)
            || entry.CommandOrPrompt.StartsWith("/live", StringComparison.OrdinalIgnoreCase);
        if (!refused && !declined && entry.Kind is not ("explain" or "assistant-explain" or "explain-offline" or "assistant-edit" or "assistant-seed" or "analyze" or "visualize")
            && !entry.CanUndo && !isSeedOrVisualize && !entry.CommandOrPrompt.StartsWith("/wing promote ", StringComparison.Ordinal)) return;
        var bar = new AiNextActionsBar();
        if (refused || declined)
            bar.BindActions([new("Revise prompt", "Return this request to the prompt for editing", () => StageCommand(entry.CommandOrPrompt)),
                SetupAction, CadAction]);
        else
            bar.BindActions([CadAction,
                new("Edit 2D Section at η", "Open the section nearest the current slice", async () => await OpenSectionAsync()),
                new("Visualize live flow (GPU)", "Run real-time GPU 3D fluid exploration on this wing (/visualize)", () => _ = ExecuteUiSecondaryCommandAsync("/visualize")),
                new("Run polar sweep", "Choose operating points in Experiments", () => OpenManual(WorkbenchArea.Experiment)),
                new("Verify in 3D Run", "Open Run to prepare a 3D check", () => OpenManual(WorkbenchArea.Run))]);
        block.Children.Add(bar);
    }

    private void AdoptRidingBrief(FoilReq2Document doc)
    {
        activeFoilReq = doc;
        wingPane?.SetCurrent(false);
        PersistFoilReqVersion(doc);
        localAtFlow = null;
        if (controller?.Inspection is not null)
            _ = WorkOutVerdictAsync();
        RefreshAllSurfaces();
    }

    // The geometry of each revision, by its source. UI thread only; a shape does not change, so it is worked out once.
    private readonly Dictionary<string, Task<RevisionSnapshotInput>> scorecardGeometry = new(StringComparer.Ordinal);
    private int scorecardWork;
    private (object? Session, int Revisions, StudioVerdictQuestion? Question)? scorecardShows;

    /// <summary>True while a row of the scorecard is being worked out.</summary>
    internal bool IsWorkingOutScorecard => scorecardWork > 0;

    private void RefreshRevisionScorecard()
    {
        var panel = RevisionScorecardPanel;
        // It does not depend on the verdict, so a verdict that arrives leaves it, and the revisions that the person chose, as they are.
        var shows = (controller?.ActiveSession, controller?.Inspection is null ? 0 : controller.CurrentRevisionOrdinal, LocalQuestion()?.Question);
        if (panel.Children.Count > 0 && scorecardShows == shows) return;
        scorecardShows = shows;
        panel.Children.Clear();
        static TextBlock Note(string text, bool heading = false) => new()
        {
            Text = text, TextWrapping = TextWrapping.Wrap, Classes = { heading ? "pnl-head" : "pnl-cell" }
        };
        panel.Children.Add(new WrapPanel
        {
            Classes = { "toolbar-wrap" },
            Children = { Note("Revisions vs brief goals", true), ExplainAt(this, "scorecard.goal-status") }
        });
        if (controller?.Inspection == null || BriefAsTyped is not { } brief)
        {
            panel.Children.Add(Note("Open or seed a wing to compare revisions."));
            return;
        }

        panel.Children.Add(Note(StudioExplainBuilder.DescribeBriefContext(brief)));
        var session = controller.ActiveSession;
        int count = controller.CurrentRevisionOrdinal;
        var labels = Enumerable.Range(1, count).Select(n => $"r{n}").ToArray();
        var targets = RevisionGoalTargets.FromFoilReq2(brief);
        // The same load and water as the verdict, so that the lowest speed is one number on both (Ruling 438, AW-04).
        var load = TypedLoad() ?? StudioLocalLoad.Of(brief);
        double density = StudioLocalPoint.WaterOf(brief).Rho;
        targets = targets with { RiderLoadNewtons = load?.Newtons };
        var pickers = new WrapPanel { Classes = { "toolbar-wrap" } };
        var output = new StackPanel();
        output.Bind(StackPanel.SpacingProperty, this.GetResourceObservable("StackGap1"));
        panel.Children.Add(pickers);
        panel.Children.Add(output);
        var boxes = new List<ComboBox>();
        var cache = new Dictionary<string, RevisionSnapshotInput>();
        var asked = new HashSet<string>();
        for (int i = 0; i < 3; i++)
        {
            string name = $"Rev {"ABC"[i]}";
            var box = new ComboBox
            {
                Name = $"ScorecardRev{"ABC"[i]}", ItemsSource = labels,
                SelectedIndex = i < count ? Math.Max(0, count - 3) + i : -1, IsEnabled = i < count
            };
            AutomationProperties.SetName(box, name);
            ToolTip.SetTip(box, i == 0 ? "Choose the baseline for all differences (Alt+Down)" :
                $"Choose {name} to compare with Rev A (Alt+Down)");
            pickers.Children.Add(Note(name));
            pickers.Children.Add(box);
            boxes.Add(box);
        }
        foreach (var box in boxes) box.SelectionChanged += (_, _) => Render();
        Render();

        // The geometry of a revision takes some 50 ms and its first lowest speed about a second, so both are asked off the UI thread and the rows are drawn again.
        async Task WorkOut(string label, byte[] source, Task<RevisionSnapshotInput> geometry)
        {
            scorecardWork++;
            try
            {
                cache[label] = WingLowestSpeed.Into(await geometry with { RevisionLabel = label }, source, load?.Newtons, density, work: false);
                if (output.Parent == panel) Render();
                if (cache[label].LowestSpeedNotComputed != WingLowestSpeed.Working) return;
                var waiting = cache[label];
                cache[label] = await Task.Run(() => WingLowestSpeed.Into(waiting, source, load?.Newtons, density, work: true));
                if (output.Parent == panel) Render();
            }
            catch (ContractError) { if (output.Parent == panel) Render(); }   // the rows say that the geometry has no readings
            catch (Exception error)
            {
                // Nobody waits for this task, and a row that says "working out" would say so for ever.
                controller?.RecordAudit("studio", "scorecard", "failed", WorkbenchAuditLogStore.ScrubSensitiveText($"{error.GetType().Name}: {error.Message}"));
                if (cache.TryGetValue(label, out var row)) cache[label] = row with { TakeoffSpeedKnots = null, LowestSpeedNotComputed = WingLowestSpeed.Failed };
                if (output.Parent == panel) Render();
            }
            finally { scorecardWork--; }
        }

        void Render()
        {
            output.Children.Clear();
            var selected = boxes.Select(b => b.SelectedItem).OfType<string>().ToArray();
            if (selected.Length == 0) return;
            if (selected.Distinct().Count() != selected.Length)
            {
                output.Children.Add(Note("Choose a different revision in each column."));
                return;
            }
            try
            {
                bool waits = false;
                foreach (string label in selected)
                    if (!cache.ContainsKey(label) && session.AcceptedByLabel(label) is { } revision)
                    {
                        string key = Identity.Blake3(revision.Source);
                        if (!scorecardGeometry.TryGetValue(key, out var geometry))
                        {
                            if (scorecardGeometry.Count >= 64) scorecardGeometry.Clear();
                            scorecardGeometry[key] = geometry = Task.Run(() => RevisionSnapshotInput.FromFoilBytes(revision.Source, label));
                        }
                        if (geometry.IsCompleted)
                        {
                            cache[label] = WingLowestSpeed.Into(geometry.GetAwaiter().GetResult() with { RevisionLabel = label }, revision.Source, load?.Newtons, density, work: false);
                            if (cache[label].LowestSpeedNotComputed == WingLowestSpeed.Working && asked.Add(label)) _ = WorkOut(label, revision.Source, geometry);
                        }
                        else
                        {
                            waits = true;
                            if (asked.Add(label)) _ = WorkOut(label, revision.Source, geometry);
                        }
                    }
                if (waits) output.Children.Add(Note(WingLowestSpeed.WorkingRevisions));
                if (selected.Any(label => !cache.ContainsKey(label))) return;
                var report = RevisionGoalScorecard.Compare(targets, selected.Select(label => cache[label]).ToArray());
                output.Children.Add(Note(report.PlainEnglishSummary));
                if (selected.Length > 1) output.Children.Add(Note($"Differences are relative to Rev A ({selected[0]})."));
                var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,Auto" + string.Concat(selected.Select(_ => ",Auto"))) };
                void Row(string[] values, bool header = false)
                {
                    int index = grid.RowDefinitions.Count;
                    grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
                    for (int col = 0; col < values.Length; col++)
                    {
                        var cell = Note(values[col], header);
                        cell.Bind(MarginProperty, this.GetResourceObservable("Space1"));
                        Grid.SetRow(cell, index);
                        Grid.SetColumn(cell, col);
                        grid.Children.Add(cell);
                    }
                }
                Row(["Metric", "Target", .. report.RevisionLabels], true);
                foreach (var row in report.Rows)
                    Row([row.Label, row.TargetDisplay, .. row.Cells.Select(c =>
                    {
                        string status = c.Status switch
                        {
                            GoalSatisfactionKind.TightMargin => "Tight margin",
                            GoalSatisfactionKind.Informational => "Info",
                            _ => c.Status.ToString()
                        };
                        return c.DeltaVsFirstDisplay == null ? $"{c.FormattedValue}\n{status}" :
                            $"{c.FormattedValue} (Δ {c.DeltaVsFirstDisplay})\n{status}";
                    })]);
                output.Children.Add(new ScrollViewer { Content = grid, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                    VerticalScrollBarVisibility = ScrollBarVisibility.Disabled });
                foreach (string notice in report.MandatoryNotices) output.Children.Add(Note(notice));
            }
            catch (Exception)
            {
                output.Children.Add(Note("Geometry readings unavailable for this selection. Choose another revision."));
            }
        }
    }
}
