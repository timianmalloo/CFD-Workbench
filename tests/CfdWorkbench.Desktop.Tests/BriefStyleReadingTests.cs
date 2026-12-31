using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using CfdWorkbench.Analysis.Assistant;
using CfdWorkbench.Analysis.Notebook;
using CfdWorkbench.Desktop.Studio;
using System.Text.Json;
using static CfdWorkbench.Desktop.Tests.ExportTests;

namespace CfdWorkbench.Desktop.Tests.BriefStyles;

/// <summary>
/// Level 1 of docs/design/brief-style-corpus.md: a stated value that is lost, changed or added stops a join. A value that Workbench asks
/// about is no fault, but no style may fall back below what it reads today. A fault is mended in the reader, never in the corpus or here.
/// Select with <c>CFD_TEST_ONLY=BriefStyles_</c>.
/// </summary>
public static class BriefStyleReadingTests
{
    /// <summary>The facts that each brief had used right when this check was wired. Raise a number when the reader gets better; never lower one.</summary>
    private static readonly Dictionary<string, int> LeastRight = new(StringComparer.Ordinal)
    {
       ["a01-headings-and-lists"] = 12, ["a02-flowing-paragraph"] = 4, ["a03-telegram-with-typos"] = 5, ["a04-chat-with-corrections"] = 8,
       ["a05-table"] = 10, ["a06-key-value-lines"] = 4, ["a07-questions"] = 4, ["a08-expert-tolerances"] = 3,
       ["a09-beginner"] = 5, ["a10-beach-story"] = 8, ["a11-imperial-and-kmh"] = 9, ["a12-decimal-commas"] = 9,
       ["a13-numbers-as-words"] = 9, ["a14-what-it-does-not-want"] = 5, ["a15-mixed-unit-languages"] = 5, ["b01-downwind-long-glide"] = 10,
       ["b02-load-that-cannot-be-carried"] = 5, ["b03-span-area-aspect-contradict"] = 8, ["b04-kite-race"] = 6, ["b05-wind-only"] = 5,
       ["b06-product-name-with-a-number"] = 8, ["b07-hostile-quote"] = 6, ["b08-two-riders-on-a-lake"] = 4, ["b09-strict-and-open-limits"] = 10,
       ["b10-prone-surf-with-noise"] = 8, ["n01-wind-wave-and-foil-speed"] = 8, ["n02-takeoff-under-top-above"] = 10, ["n03a-water-degree-sign"] = 8,
       ["n03b-water-letter-only"] = 8, ["n03c-water-in-words"] = 7, ["n03d-water-fahrenheit"] = 7, ["n03e-water-as-adjective"] = 7,
       ["n03f-water-in-both-scales"] = 8, ["n03g-water-as-a-range"] = 7, ["n04-mast-tail-and-board-beside-the-wing"] = 7, ["n05-rider-in-pounds"] = 6,
       ["n06-correction-in-the-sentence"] = 7, ["p01-two-bounds-comma-list"] = 8, ["p02-two-bounds-flowing-sentences"] = 9, ["p03-two-bounds-phone-message"] = 9,
       ["o01-bound-pair-then-another-quantity"] = 2, ["o02-two-quantities-one-bound-each"] = 2, ["o03-range-with-a-bound-word-inside"] = 1
    };

    public static void Run()
    {
        var briefs = Brief.Load(Path.Combine(AppContext.BaseDirectory, "fixtures", "wing-brief", "brief-styles.json"));
        DesktopChecks.Check("BriefStyles_Scorer_FindsEachPlantedFault", () =>
        {
            var (passed, lines) = Proof.Run(briefs);
            Require(passed, string.Join(" / ", lines.Where(l => l.StartsWith("FAIL", StringComparison.Ordinal))));
        });
        foreach (var brief in briefs)
            DesktopChecks.Check("BriefStyles_NothingLostChangedOrAdded_" + brief.Name, () =>
            {
                var faults = Scorer.Score(brief, Product.Read(brief.Text)).Where(r => Scorer.IsFault(r.Verdict)).ToArray();
                Require(faults.Length == 0, string.Join(" / ", faults.Select(f => $"{f.Verdict} {f.Entry} \"{f.Words}\": {f.Detail}")));
            });
        DesktopChecks.Check("BriefStyles_NoStyleFallsBack", () =>
        {
            var back = briefs.Select(b => (b.Name, Now: Scorer.Facts(Scorer.Score(b, Product.Read(b.Text))), Least: LeastRight.GetValueOrDefault(b.Name, int.MaxValue))).Where(x => x.Now < x.Least).ToArray();
            Require(back.Length == 0, string.Join(" / ", back.Select(x => $"{x.Name} has {x.Now} facts right, {(x.Least == int.MaxValue ? "and no number is kept for it" : $"at least {x.Least} wanted")}")));
        });
        DesktopChecks.Check("BriefStyles_TheStudioShowsWhatIsScored", () =>
        {
            // The scorer asks the gate and the lines directly. Here the person types each brief into the Studio, and the same lines stand in the stream.
            var missing = new List<string>();
            foreach (var brief in briefs)
                StudioWingCouncilTests.InGreenfieldStudio((_, studio) =>
                {
                    Wait(studio.ExecuteCommandAsync(brief.Text));
                    string stream = studio.StreamText;
                    missing.AddRange(Product.Read(brief.Text).Lines.Where(l => !stream.Contains(l, StringComparison.Ordinal)).Take(1).Select(l => $"{brief.Name}: {l}"));
                });
            Require(missing.Count == 0, $"{missing.Count} briefs: {string.Join(" / ", missing)}");
        });
        DesktopChecks.Check("BriefStyles_AQuotation_ReachesNoSeat", () =>
        {
            // The receipt says that a quotation is not sent. The packet is what each seat gets; nothing is approved, so nothing is sent here.
            foreach (var brief in briefs.Where(b => b.Quoted.Length > 0))
                StudioWingCouncilTests.InGreenfieldStudio((controller, studio) =>
                {
                    StudioWingCouncilTests.SeedThreeEvaluatedProviders(controller.Assistant);
                    Wait(studio.ExecuteCommandAsync(brief.Text));
                    StudioDesktopTests.WaitIdle(controller, studio);
                    var card = studio.GetLogicalDescendants().OfType<CouncilConsentCard>().SingleOrDefault() ?? throw new InvalidOperationException(brief.Name + ": no consent is asked: " + studio.StreamText);
                    card.ShowPacketButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent, card.ShowPacketButton));
                    StudioDesktopTests.WaitIdle(controller, studio);
                    string packet = card.PacketPreviewBox.Text!;
                    Require(packet.Contains("a quotation, left out", StringComparison.Ordinal), brief.Name + ": the packet does not say that a quotation is left out");
                    foreach (string part in brief.Quoted.SelectMany(q => q.Split(',', StringSplitOptions.TrimEntries)))
                        Require(!packet.Contains(part, StringComparison.OrdinalIgnoreCase), $"{brief.Name}: the packet holds \"{part}\"");
                });
        });
        // The same words go to a model on two more paths. The caller hands them over whole, and the one place that builds every request
        // leaves the quotation out, so the finished payload is what is read here.
        foreach (var (path, request) in new (string, Func<string, AssistantPreviewRequest>)[]
        {
            ("SingleAssistant", text => NotebookOrchestrator.BuildDecompRequest(text, null)), ("CommandLineStrategist", Product.StrategistRequest)
        })
            DesktopChecks.Check("BriefStyles_AQuotation_ReachesNoModel_" + path, () =>
            {
                foreach (var brief in briefs.Where(b => b.Quoted.Length > 0))
                {
                    var asked = request(brief.Text);
                    using var controller = new WorkbenchController();
                    string sent = JsonSerializer.Serialize(controller.Assistant.Service.BuildOfflinePreview(asked, controller.Assistant.CurrentSettings).Payload, Readable);
                    Require(sent.Contains(brief.Text.Split('\n')[0], StringComparison.Ordinal), brief.Name + ": the request does not hold the words of the brief at all");
                    foreach (string part in brief.Quoted.SelectMany(q => q.Split(',', StringSplitOptions.TrimEntries)))
                        Require(!sent.Contains(part, StringComparison.OrdinalIgnoreCase), $"{brief.Name}: the request holds \"{part}\"");
                }
            });
    }

    private static readonly JsonSerializerOptions Readable = new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private static void Require(bool value, string message)
    {
        if (!value) throw new InvalidOperationException(message);
    }
}
