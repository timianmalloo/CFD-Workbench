using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Avalonia.VisualTree;
using CfdWorkbench.Core;

namespace CfdWorkbench.Desktop.Panes;

/// <summary>
/// The Points pane (design §11.4): the control net, typed by the Properties commit rules (one step in the section mode,
/// one undo step in the views), with selection both ways. It owns no model: <see cref="PointsView.Build"/> is the rows.
/// </summary>
public partial class PointsPane : UserControl
{
    // The mockup's grid (docs/mockups/m12c-section-editor.html .pts .pr) is Point 34 · Type 1fr · x 46 · y 46 · Kind 58 px;
    // x and y are 50 here because the shell font clips five tabular digits at 46 (captures in docs/proof/m12c-pnl).
    private const string Columns = "34,*,50,50,58";

    private static readonly string[] ScaledTokens =
    [
        "PropFontSize", "PropNoteSize", "PropLineHeight", "PropNoteLineHeight",
        "PropRowInputHeight", "PropEditBoxHeight", "CompactTargetSize"
    ];

    private WorkbenchController? controller;
    private readonly Dictionary<string, (string Text, string Error)> errors = new(StringComparer.Ordinal);
    private readonly HashSet<string> collapsed = new(StringComparer.Ordinal);
    private readonly HashSet<string> committing = new(StringComparer.Ordinal);
    private PointsModel? shown;
    private double textScale = 1;
    private bool rendering;

    /// <summary>The Text size multiplier the Points pane is drawn at (F-33 / DN-5).</summary>
    public double TextScale => textScale;

    /// <summary>F-33: scales PointsPane typography, row targets, and column widths with Text size.</summary>
    public void ApplyTextScale(double scale)
    {
        textScale = scale;
        foreach (var key in ScaledTokens)
            Resources[key] = BaseToken(key) * scale;
        Resources["PropTextScale"] = scale;
        if (shown is not null) Render(shown);
    }

    private static double BaseToken(string key) =>
        Avalonia.Application.Current?.TryFindResource(key, out var value) == true && value is double number ? number : 0;

    private string ColumnSpec()
    {
        if (textScale <= 1.01) return Columns;
        int pt = (int)Math.Round(34 * textScale);
        int num = (int)Math.Round(50 * textScale);
        int kind = (int)Math.Round(58 * textScale);
        return $"{pt},*,{num},{num},{kind}";
    }

    public PointsPane()
    {
        InitializeComponent();
        CadHelp.AddScrollTips(this);
        CadHelp.AddToHeader(this.FindControl<DockPanel>("PointsHelp")!, "cad.anchor-vs-control");
    }

    private void InitializeComponent() => AvaloniaXamlLoader.Load(this);

    /// <summary>Reports for the status strip (DR-STATUS-1): a typed x in mm is echoed in % c there.</summary>
    public event Action<StatusReport>? Reported;

    /// <summary>The last model drawn; tests read it for the rows' values.</summary>
    public PointsModel? Model => shown;

    /// <summary>The in-flight typed commit, or a completed task.</summary>
    public Task Pending { get; private set; } = Task.CompletedTask;

    public void Bind(WorkbenchController bound)
    {
        controller = bound;
        var model = PointsView.Build(bound);
        if (shown is { } before)
        {
            if (before.Section != model.Section || !Rows(before).Select(row => row.Target).SequenceEqual(Rows(model).Select(row => row.Target)))
                errors.Clear();
            // UI-LIFETIME: a refresh that changes nothing the pane shows keeps every control, so focus and typing survive.
            else if (Same(before, model)) return;
        }
        shown = model;
        // Focus survives a re-render: the focused field or point button is found again by its name.
        string? focused = (TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() as Control) is { Name: { } name } control &&
                          this.IsVisualAncestorOf(control) ? name : null;
        Render(model);
        if (focused is not null &&
            this.GetVisualDescendants().OfType<Control>().FirstOrDefault(candidate => candidate.Name == focused) is { } again)
            again.Focus();
    }

    private static IEnumerable<PointsRow> Rows(PointsModel model) => model.Groups.SelectMany(group => group.Rows);

    private static bool Same(PointsModel a, PointsModel b) =>
        a.Heading == b.Heading && a.Note == b.Note && a.Empty == b.Empty && a.Columns.SequenceEqual(b.Columns) &&
        a.Groups.Select(group => (group.Id, group.Title, group.Summary)).SequenceEqual(b.Groups.Select(group => (group.Id, group.Title, group.Summary))) &&
        Rows(a).SequenceEqual(Rows(b));

    private void Render(PointsModel model)
    {
        rendering = true;
        try
        {
            var empty = this.FindControl<StackPanel>("PointsEmpty")!;
            var head = this.FindControl<StackPanel>("PointsHead")!;
            var groups = this.FindControl<StackPanel>("PointsGroups")!;
            empty.IsVisible = model.Empty is not null;
            head.IsVisible = model.Empty is null;
            this.FindControl<TextBlock>("PointsEmptyTitle")!.Text = model.Empty?.Title ?? "";
            this.FindControl<TextBlock>("PointsEmptyBody")!.Text = model.Empty?.Body ?? "";
            var heading = this.FindControl<TextBlock>("PointsHeading")!;
            heading.Text = model.Heading ?? "";
            heading.IsVisible = model.Heading is not null;
            var note = this.FindControl<TextBlock>("PointsNote")!;
            note.Text = model.Note ?? "";
            note.IsVisible = model.Note is not null;
            var columns = this.FindControl<Grid>("PointsColumns")!;
            columns.ColumnDefinitions = new ColumnDefinitions(ColumnSpec());
            columns.Children.Clear();
            for (int index = 0; index < model.Columns.Count; index++)
            {
                var column = new TextBlock { Text = model.Columns[index] };
                column.Classes.Add("pts-col");
                column.Classes.Set("kind", index == 4);
                if (index is 2 or 3) column.TextAlignment = Avalonia.Media.TextAlignment.Right;
                Grid.SetColumn(column, index);
                columns.Children.Add(column);
            }
            groups.Children.Clear();
            foreach (var group in model.Groups) groups.Children.Add(Group(group));
        }
        finally { rendering = false; }
    }

    private Control Group(PointsGroup group)
    {
        bool open = !collapsed.Contains(group.Id);
        var header = new Button
        {
            Name = "PointsGroup_" + group.Id,
            Content = new DockPanel
            {
                Children =
                {
                    new TextBlock { Text = open ? "⌄" : "›", Classes = { "pts-note" }, Width = 12 },
                    new TextBlock { Text = group.Title, Classes = { "pts-heading" } },
                    new TextBlock { Text = group.Summary, Classes = { "pts-note" }, HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Right }
                }
            }
        };
        header.Classes.Add("pts-group");
        ToolTip.SetTip(header, $"Expand or collapse {group.Title}");
        AutomationProperties.SetName(header, group.Title);
        AutomationProperties.SetHelpText(header, open ? "Expanded" : "Collapsed");
        string headerName = "PointsGroup_" + group.Id;
        header.Click += (_, _) =>
        {
            if (!collapsed.Remove(group.Id)) collapsed.Add(group.Id);
            if (shown is not null)
            {
                Render(shown);
                this.GetVisualDescendants().OfType<Button>().FirstOrDefault(b => b.Name == headerName)?.Focus();
            }
        };
        var panel = new StackPanel { Children = { header } };
        if (open) foreach (var row in group.Rows) panel.Children.Add(Row(row));
        return panel;
    }

    private static string RowKey(PointRef target) => target.Curve + "_" + target.VertexId;

    private Control Row(PointsRow row)
    {
        string key = RowKey(row.Target);
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions(ColumnSpec()), RowDefinitions = new RowDefinitions("Auto,Auto") };
        var point = new Button { Name = "PointButton_" + key, Content = (row.Selected || row.Partner ? "⇄ " : "") + row.Point };
        point.Classes.Add("pts-point");
        ToolTip.SetTip(point, $"Select {row.Name} in the editor");
        AutomationProperties.SetName(point, row.Name + (row.Selected ? ", selected" : row.Partner ? ", paired" : ""));
        point.Click += (_, _) => SelectRow(row);
        grid.Children.Add(point);
        grid.Children.Add(Cell(row.Type, 1, false, true));
        grid.Children.Add(row.XEditable ? Field(row, key, isX: true) : Cell(row.X, 2, true, true));
        grid.Children.Add(row.YEditable ? Field(row, key, isX: false) : Cell(row.Y, 3, true, true));
        grid.Children.Add(Cell(row.Kind ?? "", 4, false, false));
        var error = new TextBlock { Name = "PointError_" + key, IsVisible = false };
        error.Classes.Add("pts-error");
        AutomationProperties.SetLiveSetting(error, AutomationLiveSetting.Assertive);   // live-region: PointError_
        Grid.SetRow(error, 1);
        Grid.SetColumnSpan(error, 5);
        if (errors.TryGetValue(key, out var held))
        {
            error.Text = held.Error;
            error.IsVisible = true;
        }
        grid.Children.Add(error);
        var border = new Border { Name = "PointRow_" + key, Child = grid, Tag = row };
        border.Classes.Add("pts-row");
        border.Classes.Set("on", row.Selected);
        border.Classes.Set("pair", row.Partner);
        border.Classes.Set("error", errors.ContainsKey(key));
        // DR-DEN-1: the whole 24 px row is the target; a press anywhere on it selects the point.
        border.AddHandler(PointerPressedEvent, (_, e) =>
        {
            if (e.Source is TextBox) return;
            SelectRow(row);
        }, RoutingStrategies.Bubble);
        return border;
    }

    private static TextBlock Cell(string text, int column, bool number, bool readOnly)
    {
        var cell = new TextBlock { Text = text };
        cell.Classes.Add("pts-cell");
        cell.Classes.Set("num", number);
        cell.Classes.Set("ro", readOnly && number);
        cell.Classes.Set("type", column == 1);
        cell.Classes.Set("kind", column == 4);
        Grid.SetColumn(cell, column);
        return cell;
    }

    private TextBox Field(PointsRow row, string key, bool isX)
    {
        string axis = isX ? "x" : "y";
        string fieldKey = key + axis;
        string initial = errors.TryGetValue(fieldKey, out var held) ? held.Text : Quantity.ForField(isX ? row.X : row.Y);
        bool escaped = false;
        var box = new TextBox
        {
            Name = (isX ? "PointX_" : "PointY_") + key,
            Text = initial,
            // Stretch, as Properties does: the presenter sized to its text measured "2.50" narrower than its tabular
            // figures draw, so a right-aligned presenter cut the last digit (UXR capture). TextAlignment right stays.
            HorizontalContentAlignment = Avalonia.Layout.HorizontalAlignment.Stretch
        };
        box.Classes.Add("prop-b");
        box.Classes.Set("error", errors.ContainsKey(fieldKey));
        string unit = shown?.Section == true ? "% chord"
            : isX ? Speech.Unit("mm")
            : PropertiesView.Curves.TryGetValue(row.Target.Curve, out var curveRows) ? Speech.Unit(curveRows.ValueUnit) : Speech.Unit("mm");
        ToolTip.SetTip(box, $"Edit {row.Name}, {axis} in {unit} (Enter to apply, Esc to cancel)");
        AutomationProperties.SetName(box, $"{row.Name}, {(shown?.Section == true ? axis : isX ? "From root" : "value")} in {unit}");
        Grid.SetColumn(box, isX ? 2 : 3);
        box.AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Key == Key.Enter)
            {
                e.Handled = true;
                Pending = CommitAsync(row, key, isX, box.Text);
            }
            else if (e.Key == Key.Escape)
            {
                e.Handled = true;
                escaped = true;
                errors.Remove(fieldKey);
                errors.Remove(key);
                box.Text = Quantity.ForField(isX ? row.X : row.Y);
                shown = null;
                if (controller is not null) Bind(controller);
            }
        }, RoutingStrategies.Tunnel);
        // F-24: commit edits on LostFocus (Tab or click-away) unless unchanged, escaped, or already refused with the same text.
        box.LostFocus += (_, _) =>
        {
            if (rendering || escaped || committing.Contains(fieldKey)) return;
            string current = box.Text ?? "";
            if (current == initial) return;
            if (errors.TryGetValue(fieldKey, out var prev) && prev.Text == current) return;
            Pending = CommitAsync(row, key, isX, current);
        };
        return box;
    }

    private void SelectRow(PointsRow row)
    {
        if (controller is null) return;
        controller.Select(new Selection.Points([row.Target]));
    }

    /// <summary>
    /// One typed value: in the section mode one step (§11.4), in the views one undo step. An invalid value is a field
    /// error at the field (UI-39) and makes no step.
    /// </summary>
    private async Task CommitAsync(PointsRow row, string key, bool isX, string? text)
    {
        if (controller is not { } bound) return;
        string axis = isX ? "x" : "y";
        string fieldKey = key + axis;
        if (!committing.Add(fieldKey)) return;
        try
        {
            string? refusal;
            string? echo = null;
            if (shown?.Section == true)
            {
                var curve = bound.SectionCurve(SectionPoints.Side(row.Target.Curve));
                var point = curve?.Points.FirstOrDefault(item => item.Id == row.Target.VertexId);
                if (point is null || bound.Section is not { } mode) return;
                double chord = Sections.Facts(mode.Draft.Bytes, mode.Draft.Assignment).StationChordMeters;
                refusal = SectionPoints.Parse(text, isX, chord, out double fraction, out echo);
                if (refusal is null)
                    refusal = await SectionPoints.CommitAsync(bound, row.Target, isX ? fraction : point.SpanMeters, isX ? point.Ordinate : fraction);
            }
            else
            {
                var point = PropertiesView.Find(bound.CurveFor, row.Target);
                var rows = PropertiesView.Curves.GetValueOrDefault(row.Target.Curve);
                if (point is null || rows is null) return;
                var family = isX ? UnitFamily.Length : rows.ValueFamily;
                string label = isX ? "From root" : rows.ValueLabel;
                if (!UnitEntry.TryParse(text, family, new Dictionary<string, double>(), out var entry))
                    refusal = PropertyCopy.NotANumber(label);
                else
                {
                    double value = entry.Value / PropertiesView.FieldScale[family];
                    refusal = await ViewCommitAsync(bound, row.Target, isX ? value : point.SpanMeters, isX ? point.Ordinate : value);
                }
            }
            if (refusal is not null)
            {
                errors[fieldKey] = (text ?? "", refusal);
                errors[key] = (text ?? "", refusal);
            }
            else
            {
                errors.Remove(fieldKey);
                errors.Remove(key);
            }
            shown = null;   // a refusal changes no row, so the field error is drawn by a forced render
            Bind(bound);
            if (refusal is null && echo is not null) Reported?.Invoke(new StatusReport(echo));
        }
        finally { committing.Remove(fieldKey); }
    }

    private static async Task<string?> ViewCommitAsync(WorkbenchController bound, PointRef target, double span, double value)
    {
        var selection = bound.Selection;
        if (!bound.BeginGesture(target, GestureInput.Typed)) return bound.Status;
        bound.Select(selection);
        bound.UpdateGesture(span, value);
        bound.FlushGestureFrame();
        var outcome = await bound.EndGestureAsync(GestureEnd.Release);
        return outcome is GestureOutcome.Refused refused ? refused.Copy : null;
    }
}
