using System.Diagnostics;
using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using CfdWorkbench.Core.Assistant;
using CfdWorkbench.Core.WingDesign;
using CfdWorkbench.Desktop.Assistant;

namespace CfdWorkbench.Desktop.Studio;

/// <summary>
/// The models that a running council waits for: one row each, with the name, what it does, its time so far and a button that drops
/// it. There is no time limit, so the person must see who is slow and be able to act on that one.
/// </summary>
internal sealed class CouncilWaitList : StackPanel
{
    private const string DropLabel = "Drop"; // COPY-2744
    private readonly Action<AssistantProviderKind> onDrop;
    private readonly DispatcherTimer clock = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly Dictionary<AssistantProviderKind, (Grid Row, TextBlock State, TextBlock Time, Button Drop)> rows = [];
    private IReadOnlyList<CouncilSeatProgress> seats = [];
    private long heardAt = Stopwatch.GetTimestamp();

    public CouncilWaitList(Action<AssistantProviderKind> onDrop)
    {
        this.onDrop = onDrop;
        Name = "CouncilWaitList";
        this.Bind(SpacingProperty, this.GetResourceObservable("StackGap1"));
        clock.Tick += (_, _) => ShowTimes();
        AttachedToVisualTree += (_, _) => clock.Start();
        DetachedFromVisualTree += (_, _) => clock.Stop();
    }

    public void Show(IReadOnlyList<CouncilSeatProgress> now)
    {
        seats = [.. now.Where(s => s.WaitedSeconds != null)];
        heardAt = Stopwatch.GetTimestamp();
        foreach (var gone in rows.Keys.Except(seats.Select(s => s.ProviderKind)).ToArray())
        {
            Children.Remove(rows[gone].Row);
            rows.Remove(gone);
        }
        foreach (var seat in seats)
        {
            // A row keeps its controls while its model works, so a click or the keyboard focus is never lost to a refresh.
            if (!rows.TryGetValue(seat.ProviderKind, out var row)) row = rows[seat.ProviderKind] = AddRow(seat);
            row.State.Text = seat.State.Split('(')[0].Trim();
            row.Drop.IsEnabled = seat.CanSkip;
        }
        IsVisible = seats.Count > 0;
        ShowTimes();
    }

    private (Grid, TextBlock, TextBlock, Button) AddRow(CouncilSeatProgress seat)
    {
        string name = $"{AssistantCopy.ProviderDisplayName(seat.ProviderKind)} · {seat.ModelId}";
        TextBlock Cell(string text, string id)
        {
            var cell = new TextBlock { Name = id, Text = text, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap };
            cell.Classes.Add("pnl-cell");
            return cell;
        }
        var who = Cell(name, $"CouncilWaitName_{seat.ProviderKind}");
        var state = Cell("", $"CouncilWaitState_{seat.ProviderKind}");
        var time = Cell("", $"CouncilWaitTime_{seat.ProviderKind}");
        time.Bind(TextBlock.FontFamilyProperty, this.GetResourceObservable("MonoFontFamily"));
        time.TextAlignment = TextAlignment.Right;
        var drop = new Button { Name = $"CouncilSkipSeatButton_{seat.ProviderKind}", Content = DropLabel, Classes = { "cli-term-action" } };
        AutomationProperties.SetName(drop, $"Drop {name}");
        ToolTip.SetTip(drop, $"Go on without {name}. Its request may still be billed.");
        drop.Click += (_, _) => onDrop(seat.ProviderKind);
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("3*,2*,Auto,Auto"), ColumnSpacing = 12 };
        Control[] cells = [who, state, time, drop];
        for (int i = 0; i < cells.Length; i++)
        {
            Grid.SetColumn(cells[i], i);
            row.Children.Add(cells[i]);
        }
        Children.Add(row);
        return (row, state, time, drop);
    }

    private void ShowTimes()
    {
        double since = Stopwatch.GetElapsedTime(heardAt).TotalSeconds;
        foreach (var seat in seats)
            if (rows.TryGetValue(seat.ProviderKind, out var row))
            {
                double waited = seat.WaitedSeconds!.Value + since;
                row.Time.Text = TimeSpan.FromSeconds(Math.Floor(waited)).ToString(waited >= 3600 ? @"h\:mm\:ss" : @"m\:ss", CultureInfo.InvariantCulture);
            }
    }
}
