using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using CfdWorkbench.Analysis;
using CfdWorkbench.Analysis.Studio;
using CfdWorkbench.Analysis.WingDesign;
using CfdWorkbench.Core;
using CfdWorkbench.Core.WingDesign;
using CfdWorkbench.Desktop.Common;
using static CfdWorkbench.Desktop.Studio.StudioWorkspaceView;

namespace CfdWorkbench.Desktop.Studio;

internal sealed record WingPreview(string Summary, bool CanPromote, IReadOnlyList<WingStationEvidence> Stations);

/// <summary>One transient comparison attached to a complete search receipt. Selection never writes geometry.</summary>
internal sealed class WingCandidatePane : StackPanel
{
    private readonly WingGoalSeekReport report;
    private readonly Func<WingGoalSeekCandidateResult, CancellationToken, Task<WingPreview>> preview;
    private readonly ListBox candidates = new() { Name = "WingCandidates", Padding = default, BorderThickness = default };
    private readonly TextBlock state = Note("");
    private readonly TextBlock detail = Note("");
    private readonly TextBlock delta = Note("");
    private readonly StackPanel evidence = new();
    private readonly Button inspect = ActionButton("Preview");
    private CancellationTokenSource? pending;
    private (bool Current, string? Taken)? current;
    private bool sorted;
    private UnitPreferences units;
    private readonly StudioLocalLoad? load;
    private readonly StackPanel table = new();
    private readonly Action<WingGoalSeekCandidateResult>? draw;

    internal AiNextActionsBar NextActions { get; } = new();
    internal Button Promote { get; } = new() { Name = "WingPromote", Content = "Promote", Classes = { "primary" } };
    internal Button Rerun { get; } = ActionButton("Rerun screening");
    internal WingGoalSeekCandidateResult? Selected => (candidates.SelectedItem as ListBoxItem)?.Tag as WingGoalSeekCandidateResult;
    internal Task PreviewReady { get; private set; } = Task.CompletedTask;

    internal WingCandidatePane(WingGoalSeekReport report,
        Func<WingGoalSeekCandidateResult, CancellationToken, Task<WingPreview>> preview, UnitPreferences? display = null, StudioLocalLoad? load = null,
        Action<WingGoalSeekCandidateResult>? draw = null)
    {
        units = display ?? UnitPreferences.RiderDefault();
        this.report = report;
        this.preview = preview;
        this.load = load;
        this.draw = draw;
        this.Bind(SpacingProperty, this.GetResourceObservable("StackGap2"));
        evidence.Bind(SpacingProperty, this.GetResourceObservable("StackGap1"));
        AutomationProperties.SetName(this, "Wing decision");
        AutomationProperties.SetName(candidates, "Compare wings. Up and Down select a wing. Enter previews it.");
        string briefId = report.BriefBlake3.Length >= 8 ? report.BriefBlake3[..8] : report.BriefBlake3;
        Children.Add(Note($"Compare wings · seed {report.Seed} · brief {briefId}", bold: true));
        Children.Add(state);
        var sort = ActionButton("Sort by drag");
        sort.Click += (_, _) =>
        {
            sorted = !sorted;
            sort.Content = sorted ? "Report order" : "Sort by drag";
            FillRows();
        };
        Children.Add(new WrapPanel { Classes = { "toolbar-wrap" }, Children = { sort, Rerun } });
        Children.Add(Note("Tier 2 · inferred proxies. Drag is weighted across speeds. Scroll right for confidence and trim."));
        table.Children.Add(Header());
        table.Children.Add(candidates);
        Children.Add(Scroll(table));
        candidates.SelectionChanged += (_, _) => Select();
        candidates.AddHandler(KeyDownEvent, HandleKeys, RoutingStrategies.Tunnel);
        Children.Add(detail);
        inspect.Click += (_, _) => RevealPreview();
        Describe(Promote, "Use the selected checked geometry as an undoable revision");
        Promote.IsEnabled = false;
        delta.Name = "WingDelta";
        delta.Bind(TextBlock.FontFamilyProperty, delta.GetResourceObservable("MonoFontFamily"));
        Children.Add(delta);
        Children.Add(new WrapPanel { Classes = { "toolbar-wrap" }, Children = { inspect, Promote } });
        Children.Add(evidence);
        Children.Add(NextActions);
        FillRows();
    }

    private Grid Header()
    {
        string force = Labels.ForceUnit(units);
        return Cells("Wing", $"Ncrit=2 {force}", $"Ncrit=4 {force}", "Margin", $"Drag {force}", "Confidence", $"Effective {force}");
    }

    internal void UpdateUnits(UnitPreferences display)
    {
        if (display == units) return;
        units = display;
        table.Children[0] = Header();
        FillRows();
    }

    internal void RevealResults() => candidates.BringIntoView();

    /// <param name="taken">The wing of this table that is open now, when that alone is why the table is out of date.</param>
    internal void SetCurrent(bool value, string? taken = null)
    {
        if (current == (value, taken)) return;
        current = (value, taken);
        table.IsVisible = value || taken is not null;
        if (NextActions.ActionButtons.FirstOrDefault() is { } primary && primary.Classes.Contains("primary"))
            primary.IsEnabled = value;
        state.Text = !value && taken is not null ? StudioCopy.WingTableTaken(taken)
            : !value ? "Out of date — wing or brief changed. Rerun before promoting."
            : report.Candidates.Any(c => c.Feasible || c.CouncilDraft) ? "Up / Down to select · Enter to preview"
            : report.Candidates.Any(IsNotDecided) ? StudioCopy.CouncilNothingOffered
            : "No feasible wings. Review the guards and revise the brief.";
        Rerun.IsVisible = !value || !report.Candidates.Any(c => c.Feasible);
        Select();
    }

    private void FillRows()
    {
        string? id = Selected?.CandidateId;
        candidates.Items.Clear();
        IEnumerable<WingGoalSeekCandidateResult> rows = report.Candidates;
        if (sorted) rows = rows.OrderBy(c => !c.Feasible).ThenBy(c => c.Misses == 2).ThenBy(c => double.IsNaN(c.WeightedDragN)).ThenBy(c => c.WeightedDragN);
        int index = 0;
        foreach (var c in rows)
        {
            string rank = WingRank(c);
            string identity = $"{rank} · {c.CandidateSlug}";
            string reason = c.Feasible ? "" : WingGuardReason(c);
            // Early refusals carry placeholder zeros. A final exploitation guard may have real measurements.
            bool measured = c.Feasible || c.WeightedDragN > 0;
            string Number(double? n, string format = "0.00") => measured ? F(n, format) : "—";
            string Force(double n) => measured && double.IsNaN(n) ? StudioCopy.NotRecorded : Number(Labels.Force(n, units));
            string confidence = measured && double.IsNaN(c.GuardVerdict.MinAnalysisConfidence)
                ? StudioCopy.NotRecorded : Number(c.GuardVerdict.MinAnalysisConfidence, "0.000");
            var content = new StackPanel();
            content.Children.Add(Cells(rank, Force(c.WeightedDragNcrit2N), Force(c.WeightedDragNcrit4N),
                Number(c.SmallestMargin?.Margin ?? c.DraftMargin?.Margin), Force(c.WeightedDragN),
                confidence, Force(c.EffectiveDragWithTrimN)));
            var title = Note($"{c.CandidateSlug} · {c.ArchetypeTitle}");
            title.MaxWidth = 338;
            title.HorizontalAlignment = HorizontalAlignment.Left;
            title.MaxLines = 2;
            title.TextTrimming = TextTrimming.CharacterEllipsis;
            content.Children.Add(title);
            if (!c.Feasible)
            {
                var guard = Note(reason);
                guard.MaxWidth = 338;
                guard.HorizontalAlignment = HorizontalAlignment.Left;
                content.Children.Add(guard);
            }
            if (measured && c.GuardVerdict.MinAnalysisConfidence < ExploitationGuard.ConfidenceWarnThreshold)
                content.Children.Add(Note("Low confidence · below 0.85"));
            var row = new ListBoxItem { Tag = c, Content = content, Padding = default, BorderThickness = default };
            string description = $"{identity} · {c.ArchetypeTitle} · {reason}";
            if (measured)
                description += $" Drag {Force(c.WeightedDragN)} {Labels.ForceUnit(units)}, Ncrit 2 {Force(c.WeightedDragNcrit2N)} {Labels.ForceUnit(units)}, " +
                    $"Ncrit 4 {Force(c.WeightedDragNcrit4N)} {Labels.ForceUnit(units)}, smallest pressure margin {Number(c.SmallestMargin?.Margin)}, " +
                    $"confidence {confidence}, effective drag {Force(c.EffectiveDragWithTrimN)} {Labels.ForceUnit(units)}";
            if (measured && Labels.ForceUnit(units) != "N")
                description += $" · SI equivalents: Ncrit 2 {F(c.WeightedDragNcrit2N)} N, Ncrit 4 {F(c.WeightedDragNcrit4N)} N";
            AutomationProperties.SetName(row, description);
            AutomationProperties.SetAutomationId(row, "WingCandidate_" + c.CandidateId);
            ToolTip.SetTip(row, description + "\n" + string.Join(", ", c.RuleCitations.Select(r => r.Title)));
            if (c.CandidateId == id) index = candidates.Items.Count;
            candidates.Items.Add(row);
        }
        // A wing outside a constraint is shown, and it is never the one that is chosen for the person. Neither is one whose place is that of an earlier rule.
        if (candidates.Items.Count > 0 && !(id is null && (candidates.Items[index] as ListBoxItem)?.Tag is WingGoalSeekCandidateResult { Feasible: true, Misses: 2 } or WingGoalSeekCandidateResult { RankedByEarlierRule: true })) candidates.SelectedIndex = index;
    }

    private void HandleKeys(object? sender, KeyEventArgs e)
    {
        if (candidates.Items.Count == 0 || e.KeyModifiers != KeyModifiers.None) return;
        if (e.Key == Key.Enter) RevealPreview();
        else if (e.Key is Key.Up or Key.Down)
        {
            candidates.SelectedIndex = Math.Clamp(candidates.SelectedIndex + (e.Key == Key.Up ? -1 : 1), 0, candidates.Items.Count - 1);
            if (candidates.SelectedItem is ListBoxItem row) row.Focus(NavigationMethod.Directional);
        }
        else return;
        e.Handled = true;
    }

    private void RevealPreview()
    {
        if (!inspect.IsEnabled) return;
        if (pending == null && !Promote.IsEnabled) Select();
        delta.BringIntoView();
    }

    internal void CancelPreview()
    {
        pending?.Cancel();
        pending = null;
    }

    private void Select()
    {
        CancelPreview();
        Promote.IsEnabled = false;
        evidence.Children.Clear();
        delta.Text = "";
        detail.Text = "";
        inspect.IsEnabled = current is { Current: true } && Selected is { Feasible: true };
        if (current is { Current: false, Taken: null } || Selected is not { } c) return;
        // A wing that misses a stated speed is promoted by a button that names it, and one outside a constraint by none (Rulings 426 and 428).
        double[] unmet = UnmetSpeeds(c);
        Promote.Content = unmet.Length > 0 && c.Misses < 2 ? StudioCopy.WingPromoteAlthough(string.Join(" and ", unmet.Select(v => v.ToString("0.##", CultureInfo.InvariantCulture))) + " kn") + (c.TipStrips is null ? "" : " and " + StudioCopy.WingTipNotJudged) : c.TipStrips is not null && c.Misses < 2 ? StudioCopy.WingPromoteTip : "Promote";
        if (c.Feasible && NextActions.ActionButtons.FirstOrDefault() is { } primary && primary.Classes.Contains("primary")) primary.IsEnabled = current is { Current: true } && unmet.Length == 0 && c.Misses < 2 && c.TipStrips is null;
        string warnings = string.Join(" ", c.GuardVerdict.Warnings.Where(w => !w.StartsWith("Suction-peak air-dam", StringComparison.Ordinal)).Select(w => WingUserText(w, "Screening warning.")));
        string rules = string.Join(" · ", c.RuleCitations.Select(r => r.Title));
        detail.Text = $"{WingRank(c)} · {c.CandidateSlug} · {c.ArchetypeTitle}\n" +
            string.Concat(WingLines(c, report.Brief.StatedLimits, load, units).Concat(TipsDroop(c) ? [StudioCopy.WingDroopRoll] : []).Concat(c.CouncilDraft ? [StudioCopy.DraftIsAnEstimate] : c.Feasible ? [StudioCopy.WingRecipesMeasured, StudioCopy.WingGridUncertainty] : []).Concat(c.SmallestMargin is null ? [] : [StudioCopy.WingScreenScope(report.Brief.DepthM.ToString("0.##", CultureInfo.InvariantCulture))]).Select(l => l + "\n")) +
            (c.Feasible ? $"Trim · {WingUserText(c.Proxies.FuselageTrimProvenance, "not applied")}" : WingGuardReason(c)) +
            (c is { Feasible: true, Misses: 2 } ? "\n" + StudioCopy.WingPromoteOutside : "") + (warnings.Length == 0 ? "" : $"\n{warnings}") + (rules.Length == 0 ? "" : $"\nRules · {rules}");
        if (c.CouncilDraft && current is { Current: true }) draw?.Invoke(c);
        ToolTip.SetTip(detail, string.Join("\n", c.RuleCitations.Select(r => r.Title)));
        if (!inspect.IsEnabled) return;
        pending = new CancellationTokenSource();
        PreviewReady = ShowPreviewAsync(c, pending);
    }

    private async Task ShowPreviewAsync(WingGoalSeekCandidateResult c, CancellationTokenSource request)
    {
        delta.Text = $"Preview · {c.CandidateSlug} · checking geometry…";
        try
        {
            var result = await preview(c, request.Token);
            if (request.IsCancellationRequested) return;
            delta.Text = $"Preview · {c.CandidateSlug}\n{result.Summary}";
            Promote.IsEnabled = result.CanPromote && c.Misses < 2;
            AutomationProperties.SetName(Promote, $"Promote {c.CandidateSlug}");
            if (result.Stations.Count > 0) ShowStations(result.Stations);
            else evidence.Children.Add(Note("No station results for this wing. Rerun screening."));
        }
        catch (OperationCanceledException) when (request.IsCancellationRequested) { }
        catch (ContractError)
        {
            if (!request.IsCancellationRequested) delta.Text = "Geometry preview unavailable. Rerun screening.";
        }
        finally
        {
            if (ReferenceEquals(pending, request)) pending = null;
            request.Dispose();
        }
    }

    private static TextBlock Note(string text, bool bold = false) => new()
    {
        Text = text, TextWrapping = TextWrapping.Wrap, FontWeight = bold ? FontWeight.SemiBold : FontWeight.Normal
    };

    private static Button ActionButton(string label)
    {
        var button = new Button { Content = label, Classes = { "cli-term-action" } };
        Describe(button, label switch
        {
            "Preview" => "Inspect geometry and station readings for this wing (Enter)",
            "Sort by drag" => "Switch between drag ranking and report order",
            "Table only" => "Show or hide the station plots",
            _ => "Repeat the screening with the current brief"
        });
        return button;
    }

    private static ScrollViewer Scroll(Control content) => new()
    {
        HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
        VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
        Content = content
    };

    private static string F(double? value, string format = "0.00") =>
        value.HasValue && double.IsFinite(value.Value) ? value.Value.ToString(format, CultureInfo.InvariantCulture) : "—";

    private static Grid Cells(params string[] fields)
    {
        // Keep both Ncrit cases and the speed together in the narrow Studio rail.
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("90,88,88,76,84,110,120") };
        for (int i = 0; i < fields.Length; i++)
        {
            var cell = Note(fields[i]);
            cell.Bind(TextBlock.FontFamilyProperty, cell.GetResourceObservable("MonoFontFamily"));
            cell.TextAlignment = i == 0 ? TextAlignment.Left : TextAlignment.Right;
            Grid.SetColumn(cell, i);
            grid.Children.Add(cell);
        }
        return grid;
    }

    private void ShowStations(IReadOnlyList<WingStationEvidence> stations)
    {
        var targets = report.Brief.OperatingTargets;
        var cruise = targets[targets.Count / 2];
        double? sigma = stations[0].ScalarSigma;
        string SpeedLabel(double kn) => $"{F(Labels.Speed(kn * DisciplinePresets.KnotsToMps, units), "0.0")} {Labels.SpeedUnit(units)}";
        string limit = sigma.HasValue ? $"scalar σ {F(sigma)} at {SpeedLabel(targets[^1].SpeedKn)}"
            : "σ unavailable in the brief";
        evidence.Children.Add(Note("Span evidence · sampled stations", bold: true));
        evidence.Children.Add(Note($"Cruise Re at {SpeedLabel(cruise.SpeedKn)} · range 50,000–1,000,000. " +
            $"Peak −Cp_min at 0–6° vs {limit}. Re, Cp and σ are dimensionless."));

        var plots = new Grid { Name = "WingPlots", ColumnDefinitions = new ColumnDefinitions("*,*"), RowDefinitions = new RowDefinitions("Auto,Auto") };
        var charts = new List<StationPlot>();
        void AddPlot(string title, Func<WingStationEvidence, double> measure, string format, params double[] limits)
        {
            var chart = new StationPlot(stations, measure, limits);
            var label = $"{title}\n{F(chart.Low, format)} … {F(chart.High, format)}";
            AutomationProperties.SetName(chart, label);
            var group = new StackPanel { Children = { Note(label), chart } };
            Grid.SetRow(group, charts.Count / 2);
            Grid.SetColumn(group, charts.Count % 2);
            plots.Children.Add(group);
            charts.Add(chart);
        }
        AddPlot("c(η) mm", r => r.Frame.ChordMeters * 1000, "0.0");
        AddPlot("z(η) mm", r => r.Frame.ElevationMeters * 1000, "0.0");
        AddPlot("Re(η)", r => r.Screen.LocalReynolds, "0", WingBriefCompiler.AdmittedReMin, WingBriefCompiler.AdmittedReMax);
        AddPlot("−Cp_min(η)", r => r.Screen.MaxSuctionNegCp, "0.00", sigma.HasValue ? [sigma.Value] : []);
        var tableOnly = ActionButton("Table only");
        tableOnly.Click += (_, _) =>
        {
            plots.IsVisible = !plots.IsVisible;
            tableOnly.Content = plots.IsVisible ? "Table only" : "Show plots";
        };
        var eta = new TextBox { Name = "WingEta", Width = 84 };
        ToolTip.SetTip(eta, "Type a span fraction from 0 to 1 and press Enter");
        AutomationProperties.SetName(eta, "Span fraction η, 0 to 1. Enter selects the nearest sampled station.");
        evidence.Children.Add(new WrapPanel
        {
            Classes = { "toolbar-wrap" },
            Children = { Note("η"), eta, tableOnly }
        });
        var slider = new Slider
        {
            Name = "WingStation", Maximum = 1, Minimum = 0, IsSnapToTickEnabled = true,
            Ticks = [.. stations.Select(s => s.Frame.Eta)]
        };
        ToolTip.SetTip(slider, "Use the arrow keys to inspect sampled stations");
        AutomationProperties.SetName(slider, "Span fraction, root to tip");
        var selected = Note("");
        selected.Name = "WingSelectedStation";
        evidence.Children.Add(slider);
        evidence.Children.Add(selected);
        evidence.Children.Add(plots);
        var table = new SelectableTextBlock { Name = "WingStationTable" };
        table.Bind(TextBlock.FontFamilyProperty, table.GetResourceObservable("MonoFontFamily"));
        evidence.Children.Add(Scroll(table));
        evidence.Children.Add(Note("η runs from root (0) to tip (1). Markers show samples only. Dashed lines show limits."));

        static string Flags(WingStationEvidence r)
        {
            string flags = r.CruiseReOutside ? " · Re outside range" :
                !r.Screen.InsideAdmittedReBracket ? " · Re outside range at another speed" : "";
            if (r.Confidence == null) flags += " · " + WingUserText(r.ConfidenceUnavailableReason, "Confidence unavailable");
            else if (r.Confidence < ExploitationGuard.ConfidenceWarnThreshold) flags += " · Low confidence (< 0.85)";
            if (r.Screen.MaxSuctionNegCp > r.ScalarSigma) flags += " · Peak exceeds σ";
            return flags;
        }

        int index = -1;
        void Pick(int i)
        {
            var row = stations[i];
            index = i;
            eta.Text = F(row.Frame.Eta, "0.###");
            selected.Text = $"Nearest sample · η {eta.Text} · c {F(row.Frame.ChordMeters * 1000)} mm · " +
                $"z {F(row.Frame.ElevationMeters * 1000)} mm · Re {F(row.Screen.LocalReynolds, "N0")} · " +
                $"−Cp_min {F(row.Screen.MaxSuctionNegCp)} · confidence {F(row.Confidence, "0.000")}{Flags(row)}";
            foreach (var chart in charts) chart.Pick(i);
            table.Text = "      η   c (mm)   z (mm)         Re  −Cp_min      σ   Conf.\n" +
                string.Join("\n", stations.Select((r, n) =>
                    $"{(n == i ? "›" : " ")}{F(r.Frame.Eta, "0.000"),6}{F(r.Frame.ChordMeters * 1000),9}" +
                    $"{F(r.Frame.ElevationMeters * 1000),9}{F(r.Screen.LocalReynolds, "N0"),11}" +
                    $"{F(r.Screen.MaxSuctionNegCp),9}{F(r.ScalarSigma),7}{F(r.Confidence, "0.000"),8}{Flags(r)}"));
        }

        int Nearest(double requested) =>
            Enumerable.Range(0, stations.Count).MinBy(n => Math.Abs(stations[n].Frame.Eta - requested));
        slider.ValueChanged += (_, _) => Pick(Nearest(slider.Value));
        eta.KeyDown += (_, e) =>
        {
            if (e.Key != Key.Enter) return;
            e.Handled = true;
            if (double.TryParse(eta.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out double value) && value is >= 0 and <= 1)
            {
                slider.Value = stations[Nearest(value)].Frame.Eta;
                eta.Text = F(slider.Value, "0.###");
            }
            else selected.Text = "Enter η between 0 and 1.";
        };
        slider.AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Key is not (Key.Left or Key.Right or Key.Up or Key.Down)) return;
            int step = e.Key is Key.Left or Key.Down ? -1 : 1;
            slider.Value = stations[Math.Clamp(index + step, 0, stations.Count - 1)].Frame.Eta;
            e.Handled = true;
        }, RoutingStrategies.Tunnel);
        Pick(0);
    }

    // Discrete samples only. No line joins missing values, and σ has exactly one scalar reference line.
    private sealed class StationPlot : Control
    {
        private readonly IReadOnlyList<WingStationEvidence> rows;
        private readonly double[] values;
        private readonly double[] limits;
        private int selected;
        internal double Low { get; }
        internal double High { get; }

        internal StationPlot(IReadOnlyList<WingStationEvidence> rows, Func<WingStationEvidence, double> measure,
            double[] limits)
        {
            this.rows = rows;
            this.limits = limits;
            values = rows.Select(measure).ToArray();
            var range = values.Where(double.IsFinite).Concat(limits).Append(0);
            Low = range.Min();
            High = range.Max();
            Height = 72;
            ActualThemeVariantChanged += (_, _) => InvalidateVisual();
        }

        internal void Pick(int index)
        {
            selected = index;
            InvalidateVisual();
        }

        public override void Render(DrawingContext context)
        {
            base.Render(context);
            IBrush? Token(string key) => Application.Current is { } app &&
                app.TryFindResource(key, ActualThemeVariant, out var resource) ? resource as IBrush : null;
            if (Token("InkBrush") is not { } ink || Token("PrimaryBrush") is not { } accent) return;
            double width = Bounds.Width - 16, height = Bounds.Height - 16;
            if (width <= 0 || height <= 0) return;
            double Y(double value) => High > Low ? 8 + height * (High - value) / (High - Low) : Bounds.Height / 2;
            var pen = new Pen(ink);
            context.DrawLine(pen, new Point(8, Y(0)), new Point(8 + width, Y(0)));
            foreach (double limit in limits)
                context.DrawLine(new Pen(ink, 1, DashStyle.Dash), new Point(8, Y(limit)), new Point(8 + width, Y(limit)));
            for (int i = 0; i < rows.Count; i++)
            {
                double x = 8 + rows[i].Frame.Eta * width;
                if (i == selected)
                    context.DrawLine(new Pen(accent, 2), new Point(x, 4), new Point(x, height + 12));
                if (!double.IsFinite(values[i])) continue;
                var p = new Point(x, Y(values[i]));
                context.DrawEllipse(ink, null, p, 3, 3);
                if (i == selected) context.DrawEllipse(null, new Pen(accent, 2), p, 6, 6);
                if (rows[i].Confidence < ExploitationGuard.ConfidenceWarnThreshold)
                {
                    var warning = new Pen(Token("WarningBrush") ?? ink, 2);
                    for (int d = -3; d <= 3; d += 3)
                        context.DrawLine(warning, p + new Vector(d - 3, 5), p + new Vector(d + 3, -5));
                }
            }
        }
    }
}
