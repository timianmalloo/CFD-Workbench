using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using CfdWorkbench.Core.Explain;
using CfdWorkbench.Core.Notebook;

namespace CfdWorkbench.Desktop.Notebook;

public sealed record ScorecardRowItem(
    string Label,
    string Target,
    string Actual,
    string Status,
    string MethodTier,
    string? Notice)
{
    public bool HasNotice => !string.IsNullOrWhiteSpace(Notice);
}

/// <summary>
/// Tab 5 (<c>Scorecard &amp; FoilReq</c>) view for <see cref="NotebookWorkspaceView"/>:
/// displays the derived <see cref="RequirementScorecardResult"/> clause table, 3-way Revision / Candidate vs Prompt Goal
/// comparison powered by <see cref="RevisionGoalScorecard"/>, comparison deltas, mandatory hydrodynamic honesty notices,
/// and copyable <c>FoilReq 1.0</c> monospace DSL.
/// </summary>
public partial class NotebookScorecardView : UserControl
{
    private const string NoneOption = "(None)";
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    private RevisionGoalTargets? goalTargets;
    private IReadOnlyList<RevisionSnapshotInput> availableRevisions = [];
    private bool syncingPickers;

    public NotebookScorecardView()
    {
        InitializeComponent();
        StaleBannerText.Text = NotebookCopy.StaleCandidatesNotice;
        CopyFoilReqButton.Click += async (_, _) => await CopyFoilReqAsync();

        RevAPicker.SelectionChanged += (_, _) => { if (!syncingPickers) RebuildGoalComparison(); };
        RevBPicker.SelectionChanged += (_, _) => { if (!syncingPickers) RebuildGoalComparison(); };
        RevCPicker.SelectionChanged += (_, _) => { if (!syncingPickers) RebuildGoalComparison(); };
    }

    public string CurrentFoilReqText => FoilReqDslBox.Text ?? "";
    public int ClauseCount { get; private set; }
    public bool LastCopySucceeded { get; private set; }
    public RevisionGoalScorecardReport? CurrentGoalComparisonReport { get; private set; }
    public int GoalCompareRowCount => CurrentGoalComparisonReport?.Rows.Count ?? 0;

    public void ConfigureExplain(Action<EngineeringExplainTopic>? onAskAiDeeper, Func<string?>? liveContextProvider)
    {
        ExplainGoalScorecardButton.OnAskAiDeeper = onAskAiDeeper;
        ExplainGoalScorecardButton.LiveContextProvider = liveContextProvider;
    }

    public void Bind(RequirementScorecardResult? scorecard, string foilReqDsl, string? versionLabel = null)
    {
        FoilReqDslBox.Text = foilReqDsl ?? "";
        FoilReqHeadingText.Text = string.IsNullOrWhiteSpace(versionLabel)
            ? "FoilReq 1.0 DSL"
            : $"FoilReq 1.0 DSL ({versionLabel})";
        CopyFoilReqButton.IsEnabled = !string.IsNullOrWhiteSpace(foilReqDsl);
        CopyReceiptText.IsVisible = false;

        if (scorecard is null)
        {
            StaleBanner.IsVisible = false;
            ComparisonCard.IsVisible = false;
            ClausesList.ItemsSource = Array.Empty<ScorecardRowItem>();
            ClauseCount = 0;
            EmptyClausesText.IsVisible = true;
            NoticesCard.IsVisible = false;
            return;
        }

        StaleBanner.IsVisible = scorecard.IsStale;

        if (scorecard.Comparison is { } cmp)
        {
            ComparisonCard.IsVisible = true;
            ComparisonTitleText.Text = $"Tier-0 comparison: {cmp.BaselineId} → {cmp.CandidateId}";
            string ldPart = cmp.DeltaLdPercent is { } dld
                ? string.Create(Inv, $" · ΔWing-only L/D {dld:+0.0;-0.0;0.0}%")
                : "";
            string toPart = cmp.DeltaTakeoffKn is { } dto
                ? string.Create(Inv, $" · ΔTakeoff {dto:+0.0;-0.0;0.0} kn")
                : "";
            ComparisonSummaryText.Text = string.Create(Inv,
                $"ΔSpan {cmp.DeltaSpanMm:+0.0;-0.0;0.0} mm · ΔArea {cmp.DeltaAreaCm2:+0.0;-0.0;0.0} cm² · Roll inertia {cmp.RollInertiaRatio:0.00}× ({cmp.DeltaRollInertiaPercent:+0.0;-0.0;0.0}%){ldPart}{toPart}");
        }
        else
        {
            ComparisonCard.IsVisible = false;
        }

        var rows = scorecard.Clauses
            .Select(c => new ScorecardRowItem(c.Label, c.TargetDisplay, c.ActualDisplay, c.Status, c.MethodTier, c.Notice))
            .ToArray();
        ClausesList.ItemsSource = rows;
        ClauseCount = rows.Length;
        EmptyClausesText.IsVisible = rows.Length == 0;

        if (scorecard.MandatoryNotices.Count > 0)
        {
            NoticesCard.IsVisible = true;
            NoticesText.Text = string.Join("\n", scorecard.MandatoryNotices);
        }
        else
        {
            NoticesCard.IsVisible = false;
        }
    }

    /// <summary>
    /// Binds the 3-way Revision / Candidate vs Prompt Goal comparison matrix (<c>Rev A</c>, <c>Rev B</c>, <c>Rev C</c>)
    /// powered by <see cref="RevisionGoalScorecard.Compare(RevisionGoalTargets, IReadOnlyList{RevisionSnapshotInput})"/>.
    /// </summary>
    public void BindGoalComparison(RevisionGoalTargets? targets, IReadOnlyList<RevisionSnapshotInput>? revisions)
    {
        int prevCount = availableRevisions.Count;
        goalTargets = targets;
        availableRevisions = revisions ?? [];

        syncingPickers = true;
        try
        {
            if (availableRevisions.Count == 0)
            {
                RevAPicker.ItemsSource = new[] { NoneOption };
                RevBPicker.ItemsSource = new[] { NoneOption };
                RevCPicker.ItemsSource = new[] { NoneOption };
                RevAPicker.SelectedIndex = 0;
                RevBPicker.SelectedIndex = 0;
                RevCPicker.SelectedIndex = 0;
                RevAPicker.IsEnabled = false;
                RevBPicker.IsEnabled = false;
                RevCPicker.IsEnabled = false;
            }
            else
            {
                string? prevA = RevAPicker.SelectedItem as string;
                string? prevB = RevBPicker.SelectedItem as string;
                string? prevC = RevCPicker.SelectedItem as string;

                string[] labels = availableRevisions.Select(r => r.RevisionLabel).ToArray();
                string[] optionalLabels = [NoneOption, .. labels];

                RevAPicker.ItemsSource = labels;
                RevBPicker.ItemsSource = optionalLabels;
                RevCPicker.ItemsSource = optionalLabels;
                RevAPicker.IsEnabled = true;
                RevBPicker.IsEnabled = labels.Length >= 2;
                RevCPicker.IsEnabled = labels.Length >= 3;

                int idxA = prevA is not null ? Array.IndexOf(labels, prevA) : -1;
                RevAPicker.SelectedIndex = idxA >= 0 ? idxA : 0;

                if (labels.Length >= 2)
                {
                    int idxB = prevCount >= 2 && prevB is not null ? Array.IndexOf(optionalLabels, prevB) : -1;
                    int defaultB = Math.Min(2, optionalLabels.Length - 1);
                    RevBPicker.SelectedIndex = idxB >= 0 ? idxB : defaultB;
                }
                else
                {
                    RevBPicker.SelectedIndex = 0;
                }

                if (labels.Length >= 3)
                {
                    int idxC = prevCount >= 3 && prevC is not null ? Array.IndexOf(optionalLabels, prevC) : -1;
                    RevCPicker.SelectedIndex = idxC >= 0 ? idxC : optionalLabels.Length - 1;
                }
                else
                {
                    RevCPicker.SelectedIndex = 0;
                }
            }
        }
        finally
        {
            syncingPickers = false;
        }

        RebuildGoalComparison();
    }

    private void RebuildGoalComparison()
    {
        GoalCompareRowsPanel.Children.Clear();
        CurrentGoalComparisonReport = null;

        if (goalTargets is null || availableRevisions.Count == 0)
        {
            GoalCompareSummaryText.Text = "Generate or open at least one revision to score candidates against your prompt goals.";
            return;
        }

        var selected = new List<RevisionSnapshotInput>(3);
        TryAddSelectedRevision(RevAPicker.SelectedItem as string, selected);
        TryAddSelectedRevision(RevBPicker.SelectedItem as string, selected);
        TryAddSelectedRevision(RevCPicker.SelectedItem as string, selected);

        if (selected.Count == 0)
            selected.Add(availableRevisions[0]);

        var report = RevisionGoalScorecard.Compare(goalTargets, selected);
        CurrentGoalComparisonReport = report;
        GoalCompareSummaryText.Text = report.PlainEnglishSummary;

        // Header row
        var headerGrid = BuildComparisonGrid(selected.Count);
        AddGridText(headerGrid, 0, "Metric", "pnl-note", bold: true, mono: false);
        AddGridText(headerGrid, 1, "Target", "pnl-note", bold: true, mono: false);
        for (int i = 0; i < report.RevisionLabels.Count; i++)
        {
            string lbl = report.RevisionLabels[i];
            int met = report.MetCountsByRevision.TryGetValue(lbl, out int m) ? m : 0;
            int gaps = report.GapCountsByRevision.TryGetValue(lbl, out int g) ? g : 0;
            AddGridText(headerGrid, i + 2, $"{lbl} ({met} met · {gaps} gap)", "pnl-note", bold: true, mono: false);
        }
        GoalCompareRowsPanel.Children.Add(headerGrid);

        foreach (var row in report.Rows)
        {
            var rowGrid = BuildComparisonGrid(selected.Count);
            AddGridText(rowGrid, 0, row.Label, "pnl-cell", bold: true, mono: false);
            AddGridText(rowGrid, 1, row.TargetDisplay, "pnl-cell", bold: false, mono: true);

            for (int i = 0; i < row.Cells.Count; i++)
            {
                var cell = row.Cells[i];
                string statusText = FormatStatus(cell.Status);
                string valueLine = string.IsNullOrEmpty(cell.DeltaVsFirstDisplay)
                    ? cell.FormattedValue
                    : $"{cell.FormattedValue} ({cell.DeltaVsFirstDisplay})";

                var valBlock = new TextBlock
                {
                    Text = valueLine,
                    Classes = { "pnl-cell" },
                    TextWrapping = TextWrapping.Wrap
                };
                valBlock.Bind(TextBlock.FontFamilyProperty, valBlock.GetResourceObservable("MonoFontFamily"));

                var statusBlock = new TextBlock
                {
                    Text = statusText,
                    FontWeight = FontWeight.SemiBold,
                    Classes = { "pnl-note" }
                };
                string brushKey = cell.Status switch
                {
                    GoalSatisfactionKind.Met => "PrimaryBrush",
                    GoalSatisfactionKind.TightMargin => "WarningBrush",
                    GoalSatisfactionKind.Gap => "DangerBrush",
                    _ => "MutedBrush"
                };
                statusBlock.Bind(TextBlock.ForegroundProperty, statusBlock.GetResourceObservable(brushKey));

                var statusChip = new Border
                {
                    Classes = { "prop-chip" },
                    HorizontalAlignment = HorizontalAlignment.Left,
                    Child = statusBlock
                };
                statusChip.Bind(Border.BorderBrushProperty, statusChip.GetResourceObservable(brushKey));

                var cellStack = new StackPanel();
                cellStack.Bind(StackPanel.SpacingProperty, cellStack.GetResourceObservable("ActivityRailBadgeGap"));
                cellStack.Children.Add(valBlock);
                cellStack.Children.Add(statusChip);
                Grid.SetColumn(cellStack, i + 2);
                rowGrid.Children.Add(cellStack);
            }

            var rowBorder = new Border { Child = rowGrid };
            rowBorder.Bind(Border.BorderBrushProperty, rowBorder.GetResourceObservable("LineBrush"));
            rowBorder.Bind(Border.BorderThicknessProperty, rowBorder.GetResourceObservable("PropRuleBottom"));
            rowBorder.Bind(Border.PaddingProperty, rowBorder.GetResourceObservable("Space1"));
            GoalCompareRowsPanel.Children.Add(rowBorder);
        }
    }

    private void TryAddSelectedRevision(string? label, List<RevisionSnapshotInput> target)
    {
        if (string.IsNullOrWhiteSpace(label) || string.Equals(label, NoneOption, StringComparison.Ordinal))
            return;
        var match = availableRevisions.FirstOrDefault(r => string.Equals(r.RevisionLabel, label, StringComparison.Ordinal));
        if (match is not null && !target.Any(x => string.Equals(x.RevisionLabel, match.RevisionLabel, StringComparison.Ordinal)))
            target.Add(match);
    }

    private static Grid BuildComparisonGrid(int revisionCount)
    {
        var cols = new ColumnDefinitions("1.2*,1.0*");
        for (int i = 0; i < revisionCount; i++)
            cols.Add(new ColumnDefinition(1.1, GridUnitType.Star));
        var grid = new Grid { ColumnDefinitions = cols };
        grid.Bind(Grid.ColumnSpacingProperty, grid.GetResourceObservable("StackGap2"));
        return grid;
    }

    private static void AddGridText(Grid grid, int col, string text, string styleClass, bool bold, bool mono)
    {
        var tb = new TextBlock
        {
            Text = text,
            Classes = { styleClass },
            TextWrapping = TextWrapping.Wrap,
            VerticalAlignment = VerticalAlignment.Center
        };
        if (bold) tb.FontWeight = FontWeight.SemiBold;
        if (mono) tb.Bind(TextBlock.FontFamilyProperty, tb.GetResourceObservable("MonoFontFamily"));
        Grid.SetColumn(tb, col);
        grid.Children.Add(tb);
    }

    private static string FormatStatus(GoalSatisfactionKind kind) => kind switch
    {
        GoalSatisfactionKind.Met => "Met",
        GoalSatisfactionKind.TightMargin => "Tight margin",
        GoalSatisfactionKind.Gap => "Gap",
        _ => "Info"
    };

    public async Task<bool> CopyFoilReqAsync()
    {
        string text = FoilReqDslBox.Text ?? "";
        if (string.IsNullOrEmpty(text))
        {
            LastCopySucceeded = false;
            return false;
        }

        try
        {
            var clipboard = TopLevel.GetTopLevel(this)?.Clipboard;
            if (clipboard is not null)
                await clipboard.SetTextAsync(text);
            LastCopySucceeded = true;
            CopyReceiptText.Text = "Copied FoilReq 1.0";
            CopyReceiptText.IsVisible = true;
            return true;
        }
        catch
        {
            LastCopySucceeded = false;
            CopyReceiptText.Text = "Clipboard unavailable";
            CopyReceiptText.IsVisible = true;
            return false;
        }
    }
}
