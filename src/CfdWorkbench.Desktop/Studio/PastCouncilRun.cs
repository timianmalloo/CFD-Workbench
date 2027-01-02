using System.Text;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using CfdWorkbench.Core.Assistant;
using CfdWorkbench.Core.Studio;
using CfdWorkbench.Core.WingDesign;

namespace CfdWorkbench.Desktop.Studio;

/// <summary>A council run that came out of the project file, to read (FR-359). The file is foreign text: this view has no button that applies
/// or sends, and it says that no check stands behind what it shows. It reads the run when the person opens it.</summary>
internal sealed class PastCouncilRun : Expander
{
    private readonly StudioCouncilRunRecord run;

    protected override Type StyleKeyOverride => typeof(Expander);

    internal PastCouncilRun(StudioCouncilRunRecord run)
    {
        this.run = run;
        Name = "PastCouncilRun";
        Header = StudioCopy.PastRunHeader(run.RecordedUtc);
        AutomationProperties.SetName(this, StudioCopy.PastRunHeader(run.RecordedUtc));
    }

    protected override void OnExpanding(Avalonia.Interactivity.CancelRoutedEventArgs e)
    {
        Content ??= Read();
        base.OnExpanding(e);
    }

    private StackPanel Read()
    {
        var page = Page();
        try
        {
            var report = StudioRecords.ReadCouncilRun(run) ?? throw new Core.ContractError("DOC-SCHEMA");
            page.Children.Add(Line(StudioCopy.PastRunNote, bold: true));
            if (CouncilModelTable.MeasuredText(report.Facts) is { } cost) page.Children.Add(Line(StudioCopy.PastRunSays(cost)));
            var seats = report.Seats.ToDictionary(s => s.SeatId, s => $"{s.ProviderKind} · {s.ModelId}", StringComparer.Ordinal);
            foreach (var fact in report.Facts.Where(f => f.Kind == "model-answer"))
            {
                string who = $"{seats[fact.Data.GetProperty("seat").GetString()!]} · {fact.Stage}";
                page.Children.Add(Line(who, bold: true));
                page.Children.Add(Words("PastRunAnswer", who, fact.Data.GetProperty("answer").GetString()!));
                Draft(page, who, fact.Data.GetProperty("foilDsl").GetString()!);
            }
            foreach (var wing in report.Candidates)
            {
                string who = $"{wing.CandidateId} · {string.Join(", ", wing.Authors.Select(a => seats[a]))}";
                page.Children.Add(Line(who, bold: true));
                Draft(page, who, Encoding.UTF8.GetString(wing.VerifyAndDecodeFoilDsl().Bytes));
            }
            // Seam FR-356: once CouncilDrafts.Measure is on main, the one button of this view belongs here. It measures the drafts above against
            // the brief of now and puts the rows into the table of a live council; no value of the file goes with them.
            var said = Page();
            foreach (var row in CouncilReportProjection.Build(report).Provenance)
                said.Children.Add(Line($"{row.StageLabel} · {row.Actor} {row.Target}: {row.Detail} {row.Verdict}".TrimEnd()));
            if (said.Children.Count > 0) page.Children.Add(new Expander { Header = StudioCopy.PastRunSaid, Content = said });
        }
        catch (Exception error) when (error is Core.ContractError or InvalidOperationException or KeyNotFoundException or ArgumentException)
        {
            page.Children.Clear();
            page.Children.Add(Line(StudioCopy.PastRunUnreadable, bold: true));
        }
        return page;
    }

    private void Draft(StackPanel page, string who, string source)
    {
        if (source.Length > 0) page.Children.Add(new Expander { Header = StudioCopy.PastRunDraft, Content = Words("PastRunDraft", who, source) });
    }

    private TextBox Words(string name, string label, string text)
    {
        var box = new TextBox { Name = name, Text = text, IsReadOnly = true, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap };
        box.Bind(MaxHeightProperty, this.GetResourceObservable("GuidedPayloadMaxHeight"));
        AutomationProperties.SetName(box, label);
        return box;
    }

    private StackPanel Page()
    {
        var page = new StackPanel();
        page.Bind(StackPanel.SpacingProperty, this.GetResourceObservable("StackGap2"));
        return page;
    }

    private static TextBlock Line(string text, bool bold = false) =>
        new() { Text = text, TextWrapping = TextWrapping.Wrap, FontWeight = bold ? FontWeight.SemiBold : FontWeight.Normal };
}
