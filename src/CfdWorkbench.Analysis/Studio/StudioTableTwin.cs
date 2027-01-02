using System.Globalization;
using System.Text;

namespace CfdWorkbench.Analysis.Studio;

/// <summary>One row of a plot's table: one drawn point (its series, x, y as written, and any qualification its figures are read with), or one gap with its reason in place of y.</summary>
public sealed record StudioTwinRow(string Series, string X, string Y, string Qualification = "");

/// <summary>The table of one shown plot: its axes and its rows, in the order the plot draws them.</summary>
public sealed record StudioTwin(string Id, string Title, string XTitle, string YTitle, IReadOnlyList<StudioTwinRow> Rows);

/// <summary>
/// Item 16 (US-8b, P5): the Table view shows each shown plot's values with exact parity: the same numbers, written with one rounding,
/// in the plot's own order. Derived from the drawn chart record on every refresh, never stored. <see cref="Mismatches"/> is the parity
/// check: it compares the rows a table shows against the chart as drawn.
/// </summary>
public static class StudioTableTwin
{
    public const string XFormat = "0.###";
    public const string YFormat = "0.####";

    /// <summary>What a gap shows in place of a value, before its reason.</summary>
    public const string NoResult = "No result: "; // COPY-1334

    public static string X(double value) => value.ToString(XFormat, CultureInfo.InvariantCulture);

    public static string Y(double value) => value.ToString(YFormat, CultureInfo.InvariantCulture);

    /// <summary>A line chart's rows: each plot's series in order, each series' points in drawn order, then its markers.</summary>
    public static StudioTwin Of(ChartModel model)
    {
        ArgumentNullException.ThrowIfNull(model);
        var rows = new List<StudioTwinRow>();
        foreach (var plot in model.Plots)
        {
            foreach (var series in plot.Series)
                foreach (var p in series.Points)
                    rows.Add(new StudioTwinRow(series.Name, X(p.X), Y(p.Y)));
            foreach (var m in plot.Markers)
                rows.Add(new StudioTwinRow("Marker · " + m.Name, X(m.X), m.Y is { } y ? Y(y) : "—"));
        }
        var first = model.Plots.Count > 0 ? model.Plots[0] : null;
        return new StudioTwin(model.Id, model.Title, first?.XTitle ?? "", first?.YTitle ?? "", rows);
    }

    /// <summary>A curve chart's rows: each series in order, its points and gaps together by case, a gap's reason in place of y.</summary>
    public static StudioTwin Of(string id, SweepChartData data)
    {
        ArgumentNullException.ThrowIfNull(data);
        var rows = new List<StudioTwinRow>();
        foreach (var series in data.Series)
        {
            var drawn = series.PrimarySegments.SelectMany(s => s.Points)
                .Select(p => (p.CaseIndex, Row: new StudioTwinRow(series.Label, X(p.X), Y(p.Y), QualificationOf(p.Qualification))));
            var gaps = series.Gaps.Select(g => (g.CaseIndex, Row: new StudioTwinRow(series.Label, X(g.X), NoResult + g.Reason)));
            rows.AddRange(drawn.Concat(gaps).OrderBy(r => r.CaseIndex).Select(r => r.Row));
        }
        return new StudioTwin(id, data.Title, data.XAxisLabel, data.YAxisLabel, rows);
    }

    private static string QualificationOf(string text) => text.StartsWith(" · ", StringComparison.Ordinal) ? text[3..] : text.Trim();

    /// <summary>
    /// The parity check: every way the shown rows differ from the drawn chart's rows (a missing, extra, reordered or differently written
    /// value), as plain sentences; empty when the table and the plot agree exactly.
    /// </summary>
    public static IReadOnlyList<string> Mismatches(StudioTwin drawn, IReadOnlyList<StudioTwinRow> shown)
    {
        ArgumentNullException.ThrowIfNull(drawn);
        ArgumentNullException.ThrowIfNull(shown);
        var found = new List<string>();
        if (shown.Count != drawn.Rows.Count)
            found.Add($"{drawn.Title}: the table has {shown.Count} rows and the plot {drawn.Rows.Count} values");
        for (int i = 0; i < Math.Min(shown.Count, drawn.Rows.Count); i++)
        {
            if (shown[i] != drawn.Rows[i])
                found.Add($"{drawn.Title}: row {i + 1} reads {Format(shown[i])} where the plot has {Format(drawn.Rows[i])}");
        }
        return found;

        static string Format(StudioTwinRow r) => r.Qualification.Length == 0 ? $"{r.Series} {r.X}, {r.Y}" : $"{r.Series} {r.X}, {r.Y} ({r.Qualification})";
    }

    /// <summary>The text of the rows, one per line: what a summary's numerals may be grounded in.</summary>
    public static string Text(IEnumerable<StudioTwin> twins)
    {
        var text = new StringBuilder();
        foreach (var twin in twins)
            foreach (var row in twin.Rows)
            {
                text.Append(row.Series).Append(' ').Append(row.X).Append(' ').Append(row.Y);
                if (row.Qualification.Length > 0) text.Append(' ').Append(row.Qualification);
                text.Append('\n');
            }
        return text.ToString();
    }
}
