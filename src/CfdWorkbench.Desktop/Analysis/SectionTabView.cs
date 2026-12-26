using Avalonia.VisualTree;
using System.Collections.Concurrent;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Threading;
using CfdWorkbench.Analysis;
using CfdWorkbench.Core;
using Avalonia.Media;

namespace CfdWorkbench.Desktop.Analysis;

/// <summary>
/// The Section view (DXM-4), hosted full size by the model area's Section document (Ruling 124): the shown station named, the
/// Section view with Cp on the profile, one chart selector over Cp, Polar, Transition and Bucket with a table twin, then the
/// station's tables. The shown station is the selected strip, else the governing cavitation station (DXM-9). The content is
/// <see cref="SectionDisplay"/>'s; this view only places it. The bottom panel's Section tab shows <see cref="Summary"/> only.
/// </summary>
public sealed class SectionTabView : UserControl
{
    private static readonly string[] Selector = ["cp", "polar", "transition", "bucket"];
    private const double ProfileHeight = 240, ChartHeight = 300;
    private readonly StackPanel root = new() { Name = "SectionTab" };
    private readonly SectionProfileView profile = new() { Height = ProfileHeight, Name = "SectionProfileView" };
    private readonly SectionChartView chart = new() { Height = ChartHeight, MinWidth = 260, Name = "SectionChart" };
    private readonly StackPanel twin = new() { Name = "section-twin", IsVisible = false };
    private readonly Dictionary<string, ToggleButton> buttons = new();
    private TextBlock? legend;
    private string chosen = "cp";
    private string? key;

    private sealed record LiveSectionPreview(
        string SurfaceHash,
        double Eta,
        double AlphaDeg,
        string HeaderText,
        SectionProfile Profile,
        ChartModel Chart,
        IReadOnlyList<ResultGroup> Groups);

    private static readonly ConcurrentDictionary<(string SurfaceHash, double Eta, double AlphaDeg), LiveSectionPreview> LivePreviewCache = new();
    private LiveSectionPreview? livePreview;
    private (string SurfaceHash, double Eta, double AlphaDeg)? inFlightLiveKey;

    public SectionTabView()
    {
        TwinToggle = new ToggleButton { Name = "SectionTwinToggle", Content = "Show table", Classes = { "prop-seg" } };
        AutomationProperties.SetName(TwinToggle, "Section chart table twin");
        TwinToggle.IsCheckedChanged += (_, _) => ShowTwin();
        ToolTip.SetTip(TwinToggle, "Switch between the section chart and its data table");
        var actions = new WrapPanel { Classes = { "toolbar-wrap" } };
        EngineeringHelp.Add(actions, "−Cp(x/c)", "section.cp-envelope");
        EngineeringHelp.Add(actions, "V_crit", "hydro.critical-speed-vcrit");
        var sculpt = new Button { Content = "Sculpt 2D Section in CAD →", Classes = { "modebar" } };
        AutomationProperties.SetName(sculpt, "Sculpt 2D Section in CAD →");
        ToolTip.SetTip(sculpt, "Open the section editor at the selected span station");
        sculpt.Click += (_, _) => Sculpt();
        actions.Children.Add(sculpt);
        Content = new StackPanel { Children = { actions, root } };
        Rebuild();
    }

    /// <summary>What the bottom panel's Section tab shows: the shown station, cl (panel) and -Cp_min as the document displays them.</summary>
    public sealed record SummaryLine(string Station, string Cl, string CpMin);

    /// <summary>The one-line summary of <see cref="Shown"/>, or null when there is no section tier.</summary>
    public SummaryLine? Summary =>
        Shown is { } shown && shown.Groups.FirstOrDefault(g => g.Title == "Estimator") is { } estimator
            ? new SummaryLine(shown.StationName, Value(estimator, Labels.ClPanel), Value(estimator, Labels.CpMinLabel))
            : null;

    private static string Value(ResultGroup group, string label) =>
        group.Rows.FirstOrDefault(r => r.Label == label) is { } row ? (row.Unit is null ? row.Value : row.Value + " " + row.Unit) : "";

    public ToggleButton TwinToggle { get; }

    /// <summary>The content last built (null when there is no section tier), for the checks.</summary>
    public SectionView? Shown { get; private set; }

    public string ChosenChart => chosen;

    /// <summary>Moves keyboard focus to the chart selector's chosen button (the document's first stop); false before there is content.</summary>
    public bool FocusSelector() => buttons.GetValueOrDefault(chosen)?.Focus() ?? false;

    public SectionChartView Chart => chart;

    public SectionProfileView ProfileView => profile;

    public IReadOnlyList<ResultGroup> Tables { get; private set; } = [];

    public void Choose(string id)
    {
        if (!Selector.Contains(id)) return;
        chosen = id;
        foreach ((string name, ToggleButton button) in buttons) button.IsChecked = name == id;
        Refresh();
    }

    private double? selectedEta;

    internal void Sculpt()
    {
        _ = this.FindAncestorOfType<Shell.ShellHost>()?.OpenCadAtStationAsync(
            selectedEta ?? Shown?.Eta ?? livePreview?.Eta ?? 0, enterSectionEditor: true);
    }

    public void Bind(AnalysisViewModel view, WorkbenchController controller)
    {
        double? eta = controller.Selection is Selection.Station station ? station.Eta : null;
        selectedEta = eta;
        var liveInsp = controller.Inspection;
        string? liveSurfaceHash = liveInsp is { Geometry.Status: GeometryStatus.Certified }
            ? liveInsp.Authored.Binding.SurfaceHash
            : null;
        bool runMatchesLiveFoil = view.Run is not null &&
            (liveSurfaceHash is null || string.Equals(view.Run.Inputs.SurfaceHash, liveSurfaceHash, StringComparison.Ordinal));

        double liveEta = Math.Clamp(eta ?? 0.0, 0.0, 0.99);
        double liveAlpha = Math.Round(controller.AnalysisOperatingPoint.AlphaDeg, 3);
        string liveSuffix = !runMatchesLiveFoil && liveSurfaceHash is not null
            ? $"|live:{liveSurfaceHash}:{liveEta:0.0000}:{liveAlpha:0.###}"
            : "";
        string next = view.RunKey + "|" + view.State + "|" + eta + "|" + view.SectionTier?.GoverningEta + "|" + controller.UnitPreferences + liveSuffix;
        if (next == key) return;
        key = next;
        Shown = null;
        livePreview = null;

        if (!runMatchesLiveFoil && liveInsp is { Geometry.Status: GeometryStatus.Certified } && !string.IsNullOrWhiteSpace(liveSurfaceHash))
        {
            var cacheKey = (liveSurfaceHash, Math.Round(liveEta, 4), liveAlpha);
            if (LivePreviewCache.TryGetValue(cacheKey, out var cached))
            {
                livePreview = cached;
                Tables = cached.Groups;
                Rebuild();
                return;
            }

            byte[]? liveBytes = null;
            try { liveBytes = controller.ActiveSession.Snapshot().Source; }
            catch (ContractError) { }

            if (liveBytes is not null)
            {
                int revOrd = Math.Max(1, controller.CurrentRevisionOrdinal);
                var assignments = liveInsp.Authored.Assignments;
                var nearest = assignments.Count > 0
                    ? assignments.MinBy(a => Math.Abs(a.Eta - liveEta))
                    : null;
                string profileName = nearest?.ProfileName ?? "root";
                string stationLabel = Labels.StationName(liveEta, eta is null);
                Tables =
                [
                    new ResultGroup("Live Section (2D)",
                    [
                        new ResultRow("Status", "Calculating 2D section profile and pressure distribution…", null, null)
                    ])
                ];
                Rebuild();
                StartLiveSectionSolve(cacheKey, liveBytes, revOrd, stationLabel, profileName, view.Run is not null);
                return;
            }
        }

        if (view.Run is not { } run || view.SectionTier is not { } tier)
        {
            Tables = view.Groups.Where(g => g.Title == "Section (2D)").ToArray();
            Rebuild();
            return;
        }
        byte[]? source = view.State == RunState.Current ? Encoding.UTF8.GetBytes(controller.AcceptedSource) : null;
        string revision = Regex.Match(view.Groups.FirstOrDefault(g => g.Title == "Provenance")?.Rows.FirstOrDefault(r => r.Label == "Inputs")?.Value ?? "", @"revision (r\d+)") is { Success: true } m
            ? m.Groups[1].Value : "r?";
        IReadOnlyList<ResultRow>? strip = eta is { } e ? AnalysisProjection.StripAt(view, e).Rows : null;
        var prefs = controller.UnitPreferences;
        profile.Preferences = prefs;
        Shown = SectionDisplay.Build(run, tier, source, eta, revision, (bytes, e, a, re) => SectionTier.UnderreadAt(bytes, e, a, re),
            strip, units: prefs.System, unitPreferences: prefs);
        // SectionDisplay's strip group still takes only the system. Use its raw forces, never rounded cell text.
        if (prefs.ForceMode == ForceUnitMode.WeightEquivalent && Shown.Profile?.Forces is { } forces)
            Shown = Shown with { Groups = Shown.Groups.Select(group => group.Title != Labels.StripTableHeading
                ? group : group with { Rows = group.Rows.Select(row => ForceRow(row, forces, prefs)).ToArray() }).ToArray() };
        Tables = Shown.Groups;
        Rebuild();
    }

    private static ResultRow ForceRow(ResultRow row, SectionForces forces, UnitPreferences prefs)
    {
        string Value(double n) => Labels.Sig3(Labels.ForcePerSpan(n, prefs));
        string unit = Labels.ForcePerSpanUnit(prefs);
        if (row.Label == Labels.LiftRow) return row with { Value = Value(forces.LiftPerSpan), Unit = unit };
        if (row.Label == Labels.InducedDragRow) return row with { Value = Value(forces.InducedPerSpan), Unit = unit };
        if (forces.ProfileLow is not { } low || forces.ProfileHigh is not { } high) return row;
        if (row.Label == Labels.TotalDragRow) return row with { Value = Value(forces.TotalPerSpan), Unit = unit };
        if (row.Label != Labels.ProfileDragRow) return row;
        string band = $"{Value(low)}–{Value(high)}";
        return forces.ProfileFlags is null ? row with { Value = band, Unit = unit }
            : row with { Value = $"{band} {unit} {Labels.FlaggedSuffix}", Unit = null };
    }

    private void StartLiveSectionSolve(
        (string SurfaceHash, double Eta, double AlphaDeg) cacheKey,
        byte[] liveBytes,
        int revOrd,
        string stationLabel,
        string profileName,
        bool hasPriorGeometryRun)
    {
        if (inFlightLiveKey == cacheKey) return;
        inFlightLiveKey = cacheKey;

        _ = Task.Run(() =>
        {
            try
            {
                var sample = PanelMethod.SampleSections(liveBytes, [cacheKey.Eta], PanelMethod.DefaultPanelCount, CancellationToken.None)[0];
                var panel = PanelMethod.Solve(sample, cacheKey.AlphaDeg, CancellationToken.None);
                var frame = Placement.Frame(liveBytes, cacheKey.Eta);

                PanelCp[] outline = panel.Upper.Concat(panel.Lower).ToArray();
                PanelCp best = panel.Upper.Count > 0 ? panel.Upper[0] : default;
                double lowest = double.PositiveInfinity;
                string side = "upper";
                int skip = PanelMethod.CpMinTrailingEdgePanelsPerSide;
                for (int i = skip; i < panel.Upper.Count; i++)
                {
                    if (panel.Upper[i].Cp < lowest)
                    {
                        lowest = panel.Upper[i].Cp;
                        best = panel.Upper[i];
                        side = "upper";
                    }
                }
                for (int i = 0; i < panel.Lower.Count - skip; i++)
                {
                    if (panel.Lower[i].Cp < lowest)
                    {
                        lowest = panel.Lower[i].Cp;
                        best = panel.Lower[i];
                        side = "lower";
                    }
                }

                double cpLow = outline.Min(p => p.Cp);
                double cpHigh = outline.Max(p => p.Cp);
                string shortHash = cacheKey.SurfaceHash.Length >= 8 ? cacheKey.SurfaceHash[..8] : cacheKey.SurfaceHash;
                var secProfile = new SectionProfile(
                    Outline: outline,
                    CpMinPanel: best,
                    Side: side,
                    CpLow: cpLow,
                    CpHigh: cpHigh,
                    Caption: string.Create(CultureInfo.InvariantCulture, $"r{revOrd} ({shortHash}) · {stationLabel} · {profileName}"),
                    Tier: $"PanelMethod {panel.StationCount}p · {PanelMethod.ModelLabel}",
                    Cavitation: string.Create(CultureInfo.InvariantCulture, $"Live 2D section at α = {cacheKey.AlphaDeg:0.00}° · −Cp_min = {-panel.CpMin:0.00}"));

                var upperPts = panel.Upper.Select(p => new ChartPoint(p.X, p.Cp)).OrderBy(p => p.X).ToArray();
                var lowerPts = panel.Lower.Select(p => new ChartPoint(p.X, p.Cp)).OrderBy(p => p.X).ToArray();
                var cpPlot = new ChartPlot(
                    Title: "Pressure coefficient (−Cp upward)",
                    XTitle: "x/c",
                    YTitle: "Cp",
                    InvertY: true,
                    Series:
                    [
                        new("Upper Cp", upperPts, Dashed: false, Marker: "none", Colour: 0),
                        new("Lower Cp", lowerPts, Dashed: true, Marker: "none", Colour: 3)
                    ],
                    Markers: [new(string.Create(CultureInfo.InvariantCulture, $"Cp_min {panel.CpMin:0.00}"), best.X, panel.CpMin)]);

                var cpChart = new ChartModel(
                    Id: "cp",
                    Title: "Pressure (Cp)",
                    Plots: [cpPlot],
                    Legend: "Upper solid · Lower dashed",
                    Label: string.Create(CultureInfo.InvariantCulture, $"Live geometry r{revOrd} · α = {cacheKey.AlphaDeg:0.00}°"));

                string note = hasPriorGeometryRun
                    ? "Active foil geometry moved ahead of the last 3D Analysis run. Click Evaluate in Analysis to refresh 3D coupled strips and polars."
                    : "Live 2D section from the active foil. Click Evaluate in Analysis to compute 3D spanwise coupling and polar tables.";

                ResultGroup[] groups =
                [
                    new ResultGroup("Live Section (2D)",
                    [
                        new ResultRow("Revision", string.Create(CultureInfo.InvariantCulture, $"r{revOrd} · {shortHash}"), null, null),
                        new ResultRow("Station", stationLabel, null, null),
                        new ResultRow("Profile", profileName, null, null),
                        new ResultRow("Placed chord", string.Create(CultureInfo.InvariantCulture, $"{frame.ChordMeters * 1000.0:0.0}"), "mm", null),
                        new ResultRow("Placed thickness", string.Create(CultureInfo.InvariantCulture, $"{frame.ThicknessRatio * 100.0:0.00}"), "% c", null),
                        new ResultRow("Placed twist", string.Create(CultureInfo.InvariantCulture, $"{frame.TwistDegrees:0.00}"), "deg", null),
                        new ResultRow(Labels.ClPanel, string.Create(CultureInfo.InvariantCulture, $"{panel.Cl:0.000}"), null, PanelMethod.ModelLabel),
                        new ResultRow(Labels.CpMinLabel, string.Create(CultureInfo.InvariantCulture, $"{-panel.CpMin:0.00}"), null, PanelMethod.ModelLabel),
                        new ResultRow("Scope", note, null, null)
                    ])
                ];

                var built = new LiveSectionPreview(
                    cacheKey.SurfaceHash,
                    cacheKey.Eta,
                    cacheKey.AlphaDeg,
                    string.Create(CultureInfo.InvariantCulture, $"{stationLabel} · Live revision r{revOrd}"),
                    secProfile,
                    cpChart,
                    groups);

                if (LivePreviewCache.Count >= 64)
                    LivePreviewCache.Clear();
                LivePreviewCache[cacheKey] = built;

                Dispatcher.UIThread.Post(() =>
                {
                    if (inFlightLiveKey == cacheKey)
                        inFlightLiveKey = null;
                    if (key is not null && key.Contains($"|live:{cacheKey.SurfaceHash}:{cacheKey.Eta:0.0000}:{cacheKey.AlphaDeg:0.###}", StringComparison.Ordinal))
                    {
                        livePreview = built;
                        Tables = built.Groups;
                        Rebuild();
                    }
                });
            }
            catch (Exception)
            {
                Dispatcher.UIThread.Post(() =>
                {
                    if (inFlightLiveKey == cacheKey)
                        inFlightLiveKey = null;
                });
            }
        });
    }

    private void Rebuild()
    {
        root.Children.Clear();
        buttons.Clear();
        foreach (Control kept in new Control[] { TwinToggle, profile, chart, twin }) (kept.Parent as Panel)?.Children.Remove(kept);
        if (Shown is null)
        {
            if (livePreview is { } preview)
            {
                var liveLayout = new Grid { ColumnDefinitions = new ColumnDefinitions("3*,2*"), Margin = new Thickness(12) };
                var liveLeft = new StackPanel { Spacing = 8, Margin = new Thickness(0, 0, 16, 0) };
                var liveRight = new StackPanel { Spacing = 8 };
                Grid.SetColumn(liveRight, 1);
                liveLayout.Children.Add(liveLeft);
                liveLayout.Children.Add(liveRight);
                root.Children.Add(liveLayout);
                liveLeft.Children.Add(new TextBlock { Name = "SectionHeader", Text = preview.HeaderText, Classes = { "heading" } });
                var liveBar = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
                liveBar.Children.Add(new Border { Classes = { "prop-seg-box" }, Child = new StackPanel { Orientation = Orientation.Horizontal, Children = { TwinToggle } } });
                liveLeft.Children.Add(liveBar);
                liveLeft.Children.Add(profile);
                liveLeft.Children.Add(chart);
                liveLeft.Children.Add(twin);
                legend = new TextBlock { Name = "SectionChartLegend", Classes = { "pnl-note" } };
                liveLeft.Children.Add(legend);
                ApplyModelToChartAndTwin(preview.Profile, preview.Chart);
                foreach (ResultGroup group in preview.Groups)
                    liveRight.Children.Add(AnalysisPanel.Table("section-live-table", group));
                return;
            }
            foreach (ResultGroup group in Tables) root.Children.Add(AnalysisPanel.Table("section-table", group));
            if (Tables.Count == 0) root.Children.Add(new TextBlock { Text = Labels.NoResult, Classes = { "pnl-note" } });
            return;
        }
        // The document: charts left (header, selector, profile, chart), the station's tables right (mockup states B and C).
        var layout = new Grid { ColumnDefinitions = new ColumnDefinitions("3*,2*"), Margin = new Thickness(12) };
        var left = new StackPanel { Spacing = 8, Margin = new Thickness(0, 0, 16, 0) };
        var right = new StackPanel { Spacing = 8 };
        Grid.SetColumn(right, 1);
        layout.Children.Add(left);
        layout.Children.Add(right);
        root.Children.Add(layout);
        left.Children.Add(new TextBlock { Name = "SectionHeader", Text = Shown.StationName, Classes = { "heading" } });
        // The chart selector and the table toggle use the group value row's Set to | Move by switch style (Styles.axaml prop-seg).
        var bar = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        var segments = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (string id in Selector)
        {
            var button = new ToggleButton { Name = "SectionChart-" + id, Content = Shown.Charts.First(c => c.Id == id).Title,
                Classes = { "prop-seg" }, IsChecked = id == chosen };
            ToolTip.SetTip(button, $"Show the {button.Content} section chart");
            AutomationProperties.SetName(button, "Chart: " + button.Content);
            string captured = id;
            button.Click += (_, _) => Choose(captured);
            buttons[id] = button;
            segments.Children.Add(button);
        }
        bar.Children.Add(new Border { Classes = { "prop-seg-box" }, Child = segments });
        bar.Children.Add(new Border { Classes = { "prop-seg-box" }, Child = new StackPanel { Orientation = Orientation.Horizontal, Children = { TwinToggle } } });
        left.Children.Add(bar);
        left.Children.Add(profile);
        left.Children.Add(chart);
        left.Children.Add(twin);
        legend = new TextBlock { Name = "SectionChartLegend", Classes = { "pnl-note" } };
        left.Children.Add(legend);
        Refresh();
        // The mockup's compact Stations table replaces the "Station" name row (the header carries it) and the text "Stations" group.
        if (Shown.StationTable is { } stations) right.Children.Add(StationsTable(stations, Shown.StationsCaption));
        foreach (ResultGroup group in Shown.Groups.Where(g => Shown.StationTable is null || g.Title is not ("Station" or "Stations"))) right.Children.Add(AnalysisPanel.Table("section-" + group.Title.ToLowerInvariant().Replace(' ', '-').Replace("-", "") + "-table", group));
    }

    // Station (η) · α_eff ° · −Cp_min · Cavitation; the shown station is highlighted and named "shown" for assistive technology.
    private static StackPanel StationsTable(IReadOnlyList<StationTableRow> rows, string? caption)
    {
        var table = new StackPanel { Name = "section-stations-table", Margin = new Thickness(0, 0, 0, 6) };
        AutomationProperties.SetName(table, "Stations");
        table.Children.Add(new TextBlock { Text = "Stations", Classes = { "pnl-head" } });
        if (caption is not null) // Ruling 147, COPY-411: the count above the table; assistive technology reads it as the table's description
        {
            table.Children.Add(new TextBlock { Name = "section-stations-caption", Text = caption, Classes = { "pnl-note" }, Margin = new Thickness(4, 0, 4, 2) });
            AutomationProperties.SetHelpText(table, caption);
        }
        Grid Row(params string[] cells)
        {
            var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*,*,2*") };
            for (int i = 0; i < cells.Length; i++)
            {
                var cell = new TextBlock
                {
                    Text = cells[i],
                    Classes = { "pnl-cell" },
                    Margin = new Thickness(4, 1),
                    TextAlignment = i is 1 or 2 ? TextAlignment.Right : TextAlignment.Left
                };
                Grid.SetColumn(cell, i);
                grid.Children.Add(cell);
            }
            return grid;
        }
        var head = Row("Station", "α_eff °", Labels.CpMinLabel, "Cavitation");
        foreach (TextBlock cell in head.Children.OfType<TextBlock>()) cell.FontWeight = Avalonia.Media.FontWeight.SemiBold;
        table.Children.Add(head);
        foreach (StationTableRow row in rows)
        {
            var holder = new StackPanel { Name = "section-station-row" };
            holder.Children.Add(Row(row.Station, row.AlphaEff, row.CpMin, row.Cavitation));
            if (row.NotMeasured is { } note) holder.Children.Add(new TextBlock { Text = note, Classes = { "pnl-note" }, Margin = new Thickness(4, 0) });
            var item = new Border { Child = holder };
            if (row.IsShown)
            {
                item.Bind(Border.BackgroundProperty, item.GetResourceObservable("SurfaceSoftBrush"));
                AutomationProperties.SetName(item, row.Station + ", shown");
            }
            table.Children.Add(item);
        }
        return table;
    }

    private void Refresh()
    {
        if (Shown is null) return;
        ChartModel model = Shown.Charts.First(c => c.Id == chosen);
        ApplyModelToChartAndTwin(Shown.Profile, model);
    }

    private void ApplyModelToChartAndTwin(SectionProfile? sectionProfile, ChartModel model)
    {
        profile.Model = sectionProfile;
        chart.Model = model;
        if (legend is not null)
            legend.Text = string.Join(" · ", new[] { model.Unavailable, model.Legend, model.Label }.Where(s => !string.IsNullOrEmpty(s)));
        twin.Children.Clear();
        var twinRows = new StackPanel { Spacing = 4 };
        foreach (ChartPlot plot in model.Plots)
        {
            twinRows.Children.Add(new TextBlock { Text = plot.Title, Classes = { "pnl-head" }, Margin = new Thickness(4, 4, 4, 2) });
            twinRows.Children.Add(TwinRow(head: true, "Series", plot.XTitle, plot.YTitle));
            foreach (ChartSeries series in plot.Series)
            {
                foreach (ChartPoint p in series.Points)
                {
                    twinRows.Children.Add(TwinRow(head: false, series.Name,
                        p.X.ToString("0.###", CultureInfo.InvariantCulture),
                        p.Y.ToString("0.####", CultureInfo.InvariantCulture)));
                }
            }
            foreach (ChartMarker m in plot.Markers)
            {
                twinRows.Children.Add(TwinRow(head: false, "Marker · " + m.Name,
                    m.X.ToString("0.###", CultureInfo.InvariantCulture),
                    m.Y is { } yVal ? yVal.ToString("0.####", CultureInfo.InvariantCulture) : "—"));
            }
        }
        twin.Children.Add(new ScrollViewer
        {
            MaxHeight = ChartHeight,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = twinRows
        });
        ShowTwin();
    }

    private static Grid TwinRow(bool head, string series, string xText, string yText)
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("2*,*,*") };
        string[] values = [series, xText, yText];
        for (int i = 0; i < values.Length; i++)
        {
            var cell = new TextBlock
            {
                Text = values[i],
                Classes = { "pnl-cell" },
                FontWeight = head ? FontWeight.SemiBold : FontWeight.Normal,
                TextAlignment = i == 0 ? TextAlignment.Left : TextAlignment.Right,
                Margin = new Thickness(4, 1)
            };
            Grid.SetColumn(cell, i);
            grid.Children.Add(cell);
        }
        return grid;
    }

    private void ShowTwin()
    {
        bool table = TwinToggle.IsChecked == true;
        twin.IsVisible = table;
        chart.IsVisible = !table;
        TwinToggle.Content = table ? "Show chart" : "Show table";
    }
}
